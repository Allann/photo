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
        app.MapGet("/gallery/recent", Recent);
        app.MapPut("/works/{id:guid}/exhibited", Exhibit).RequireAuthorization();
        app.MapDelete("/works/{id:guid}/exhibited", Unexhibit).RequireAuthorization();
        app.MapPut("/members/me/gallery/order", Reorder).RequireAuthorization();

        return app;
    }

    /// <summary>
    /// Recent public Works from across Member Galleries. A Work appears here only when its owner has
    /// Exhibited it, which is their existing consent for public viewing. The response intentionally
    /// contains thumbnails only, so it is safe for guests and marketing surfaces.
    /// </summary>
    private static async Task<IResult> Recent(int? limit, PhotoDbContext db, CancellationToken ct)
    {
        var take = Math.Clamp(limit ?? 6, 1, 24);
        var works = await (
            from work in db.Works
            join owner in db.Users on work.OwnerId equals owner.Id
            join version in db.WorkVersions on work.Id equals version.WorkId
            where work.Exhibit != null
                && !db.WorkVersions.Any(later => later.WorkId == work.Id && later.Number > version.Number)
            orderby work.Exhibit!.Since descending
            select new CommunityGalleryWorkResponse(
                owner.Id.Id,
                owner.DisplayName.Value,
                work.Id.Id,
                version.ThumbnailId.Value,
                work.Exhibit!.Since.Value))
            .Take(take)
            .ToListAsync(ct);

        return Results.Ok(new CommunityGalleryResponse(works));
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

        var signedIn = context.GetMemberId() is not null;
        var items = works.Select(w => GalleryWorkResponse.From(w, signedIn, owner.IsPaidTier)).ToList();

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
        // Only Exhibited Works can be in a Series.
        foreach (var series in await db.Series.Where(s => s.OwnerId == work.OwnerId).ToListAsync(ct))
            series.Remove(work.Id);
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
