using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Shared;
using photo.Api.Features.Works;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Works;
using photo.Infrastructure.Data;

namespace photo.Api.Features.MemberGallery;

/// <summary>
/// The Member Gallery: a Member's public page of the Works they choose to Exhibit, independent of Groups.
/// </summary>
public static class GalleryEndpoints
{
    private const int DefaultPageSize = 24;
    private const int MaxPageSize = 100;

    public static IEndpointRouteBuilder MapGalleryEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/members/{id:guid}/gallery", Get);
        app.MapPut("/works/{id:guid}/exhibited", Exhibit).RequireAuthorization();
        app.MapDelete("/works/{id:guid}/exhibited", Unexhibit).RequireAuthorization();
        app.MapPut("/members/me/gallery/order", Reorder).RequireAuthorization();

        return app;
    }

    private static async Task<IResult> Get(
        Guid id,
        int? page,
        int? pageSize,
        HttpContext context,
        PhotoDbContext db,
        CancellationToken ct)
    {
        var memberId = new MemberId(id);
        var owner = await db.Users.FirstOrDefaultAsync(u => u.Id == memberId, ct);
        if (owner is null) return Results.NotFound();

        var size = Math.Clamp(pageSize ?? DefaultPageSize, 1, MaxPageSize);
        var number = Math.Max(page ?? 1, 1);

        var exhibited = db.Works.Where(w => w.OwnerId == memberId && w.Exhibit != null);
        var total = await exhibited.CountAsync(ct);
        var works = await exhibited
            .OrderBy(w => w.Exhibit!.Position)
            .ThenBy(w => w.Exhibit!.Since)
            .Skip((number - 1) * size)
            .Take(size)
            .ToListAsync(ct);

        // Guests get Thumbnails (the interim image endpoint has no medium tier for Paid Tier owners yet);
        // signed-in Members get full resolution.
        var signedIn = context.GetMemberId() is not null;

        var items = works.Select(w =>
        {
            var v = w.CurrentVersion;
            return new GalleryWorkResponse(
                w.Id.Id,
                w.Exhibit!.Position,
                v.Id.Id,
                v.Number,
                v.ThumbnailId.Value,
                signedIn ? v.MasterId.Value : v.ThumbnailId.Value,
                ExifResponse.From(v.Exif),
                w.ShootingContext?.Value,
                w.Exhibit.Since.Value);
        }).ToList();

        return Results.Ok(new GalleryResponse(owner.Id.Id, owner.DisplayName.Value, total, number, size, items));
    }

    private static async Task<IResult> Exhibit(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var (work, error) = await WorkEndpoints.LoadOwnedAsync(id, context, db, ct);
        if (error is not null) return error;
        if (work!.Exhibit is not null) return Results.Ok(WorkResponse.From(work));

        var owner = await db.Users.SingleAsync(u => u.Id == work.OwnerId, ct);
        var exhibited = db.Works.Where(w => w.OwnerId == work.OwnerId && w.Exhibit != null);
        var count = await exhibited.CountAsync(ct);

        if (!ExhibitLimit.AllowsAnother(owner.Tier, count))
            return Results.Conflict($"Free Tier Members may Exhibit up to {ExhibitLimit.FreeTier} Works.");

        var last = await exhibited.MaxAsync(w => (int?)w.Exhibit!.Position, ct) ?? 0;
        work.ExhibitAt(last + 1, new UtcTimestamp(DateTime.UtcNow));
        await db.SaveChangesAsync(ct);

        return Results.Ok(WorkResponse.From(work));
    }

    private static async Task<IResult> Unexhibit(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var (work, error) = await WorkEndpoints.LoadOwnedAsync(id, context, db, ct);
        if (error is not null) return error;

        work!.Unexhibit();
        await db.SaveChangesAsync(ct);
        return Results.Ok(WorkResponse.From(work));
    }

    /// <summary>Sets the gallery order. The list must name exactly the Member's Exhibited Works.</summary>
    private static async Task<IResult> Reorder(
        GalleryOrderRequest request,
        HttpContext context,
        PhotoDbContext db,
        CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var exhibited = await db.Works.Where(w => w.OwnerId == memberId && w.Exhibit != null).ToListAsync(ct);
        var requested = request.WorkIds ?? [];

        if (requested.Count != exhibited.Count
            || requested.Distinct().Count() != requested.Count
            || !exhibited.All(w => requested.Contains(w.Id.Id)))
            return Results.BadRequest("The order must list each of your Exhibited Works exactly once.");

        foreach (var work in exhibited)
            work.MoveInGallery(requested.ToList().IndexOf(work.Id.Id) + 1);

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}
