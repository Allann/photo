using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Shared;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Works;
using photo.Infrastructure.Data;

namespace photo.Api.Features.MemberGallery;

/// <summary>
/// Series: named, ordered selections of a Member's Exhibited Works, shown in their Member Gallery.
/// Creating and changing Series is Paid Tier; an owner may always delete their own.
/// </summary>
public static class SeriesEndpoints
{
    private const string PaidTierOnly = "Series are a Paid Tier feature.";

    public static IEndpointRouteBuilder MapSeriesEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/members/{id:guid}/series", ForGallery);

        var mine = app.MapGroup("/members/me/series").RequireAuthorization();
        mine.MapGet("/", ListMine);
        mine.MapPost("/", Create);
        mine.MapPut("/order", Reorder);

        var series = app.MapGroup("/series").RequireAuthorization();
        series.MapMethods("/{id:guid}", ["PATCH"], Update);
        series.MapPut("/{id:guid}/works", SetWorks);
        series.MapDelete("/{id:guid}", Delete);

        return app;
    }

    /// <summary>The Member Gallery's Series, each with its Works in the chosen order.</summary>
    private static async Task<IResult> ForGallery(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = new MemberId(id);
        var owner = await db.Users.FirstOrDefaultAsync(u => u.Id == memberId, ct);
        if (owner is null) return Results.NotFound();
        // Hidden, not deleted, once a Paid Tier lapse's grace period is over.
        if (!PaidTierLapse.ShowsSeries(owner.Tier, new UtcTimestamp(DateTime.UtcNow))) return Results.Ok(Array.Empty<GallerySeriesResponse>());

        var series = await db.Series.Where(s => s.OwnerId == memberId).OrderBy(s => s.Position).ToListAsync(ct);
        var works = (await db.Works.Where(w => w.OwnerId == memberId && w.Exhibit != null).ToListAsync(ct))
            .ToDictionary(w => w.Id);
        var signedIn = context.GetMemberId() is not null;

        return Results.Ok(series.Select(s => new GallerySeriesResponse(
            s.Id.Id,
            s.Name.Value,
            s.Description?.Value,
            s.Entries
                .Where(e => works.ContainsKey(e.WorkId))
                .Select(e => GalleryWorkResponse.From(works[e.WorkId], signedIn, owner.IsPaidTier))
                .ToList())));
    }

    private static async Task<IResult> ListMine(HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var series = await db.Series.Where(s => s.OwnerId == memberId).OrderBy(s => s.Position).ToListAsync(ct);
        return Results.Ok(series.Select(SeriesResponse.From));
    }

    private static async Task<IResult> Create(CreateSeriesRequest request, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var (memberId, gate) = await PaidMemberAsync(context, db, ct);
        if (gate is not null) return gate;

        Series series;
        try
        {
            var last = await db.Series.Where(s => s.OwnerId == memberId).MaxAsync(s => (int?)s.Position, ct) ?? 0;
            series = Series.Create(memberId!, new SeriesName(request.Name), SeriesDescription.FromOptional(request.Description),
                last + 1, new UtcTimestamp(DateTime.UtcNow));
        }
        catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }

        db.Series.Add(series);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/series/{series.Id.Id}", SeriesResponse.From(series));
    }

    private static async Task<IResult> Update(Guid id, UpdateSeriesRequest request, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var (series, gate) = await LoadOwnedAsync(id, context, db, requirePaid: true, ct);
        if (gate is not null) return gate;

        try
        {
            if (request.Name is not null) series!.Rename(new SeriesName(request.Name));
            if (request.Description is not null) series!.Describe(SeriesDescription.FromOptional(request.Description));
        }
        catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }

        await db.SaveChangesAsync(ct);
        return Results.Ok(SeriesResponse.From(series!));
    }

    /// <summary>Adds, removes and reorders the Works in a Series in one go.</summary>
    private static async Task<IResult> SetWorks(Guid id, SeriesWorksRequest request, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var (series, gate) = await LoadOwnedAsync(id, context, db, requirePaid: true, ct);
        if (gate is not null) return gate;

        var ids = (request.WorkIds ?? []).Select(w => new WorkId(w)).ToList();
        var exhibited = await db.Works.Where(w => w.OwnerId == series!.OwnerId && w.Exhibit != null).ToListAsync(ct);

        try { series!.SetWorks(ids, exhibited); }
        catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }

        await db.SaveChangesAsync(ct);
        return Results.Ok(SeriesResponse.From(series));
    }

    private static async Task<IResult> Reorder(SeriesOrderRequest request, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var (memberId, gate) = await PaidMemberAsync(context, db, ct);
        if (gate is not null) return gate;

        var series = await db.Series.Where(s => s.OwnerId == memberId).ToListAsync(ct);
        var requested = (request.SeriesIds ?? []).ToList();
        if (requested.Count != series.Count
            || requested.Distinct().Count() != requested.Count
            || !series.All(s => requested.Contains(s.Id.Id)))
            return Results.BadRequest("The order must list each of your Series exactly once.");

        foreach (var s in series) s.MoveTo(requested.IndexOf(s.Id.Id) + 1);

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Deleting a Series never un-Exhibits its Works. Allowed on any tier.</summary>
    private static async Task<IResult> Delete(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var (series, gate) = await LoadOwnedAsync(id, context, db, requirePaid: false, ct);
        if (gate is not null) return gate;

        db.Series.Remove(series!);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<(MemberId? MemberId, IResult? Gate)> PaidMemberAsync(HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return (null, Results.Unauthorized());

        var member = await db.Users.FirstOrDefaultAsync(u => u.Id == memberId, ct);
        return member is { IsPaidTier: true }
            ? (memberId, null)
            : (null, Results.Json(new { message = PaidTierOnly }, statusCode: StatusCodes.Status403Forbidden));
    }

    private static async Task<(Series? Series, IResult? Gate)> LoadOwnedAsync(
        Guid id, HttpContext context, PhotoDbContext db, bool requirePaid, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return (null, Results.Unauthorized());

        var sid = new SeriesId(id);
        var series = await db.Series.FirstOrDefaultAsync(s => s.Id == sid, ct);
        if (series is null) return (null, Results.NotFound());
        if (!series.IsOwnedBy(memberId)) return (null, Results.Forbid());

        if (requirePaid)
        {
            var (_, gate) = await PaidMemberAsync(context, db, ct);
            if (gate is not null) return (null, gate);
        }
        return (series, null);
    }
}
