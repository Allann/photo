using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Posts;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Infrastructure.Data;
using photo.Infrastructure.Features.ImageIngest;
using photo.Infrastructure.Features.ImageServing;

namespace photo.Api.Features.ImageServing;

/// <summary>
/// All image delivery (ADR-0003). Chooses the quality tier, applies the visible watermark at serve time
/// (stored files are never altered) and enforces who may see a Version at all.
/// </summary>
/// <remarks>
/// Tiers, by caller and the image asked for (<c>?context=gallery</c> marks a Member Gallery request):
/// - Thumbnail id: the Thumbnail, for anyone who may see the Version.
/// - Master id, guest: Medium only in the Member Gallery of a Paid Tier owner; otherwise 404. Never full resolution.
/// - Master id, signed in: Full in the Member Gallery (an Exhibited Work's current Version); Medium anywhere else.
/// </remarks>
public static class ImageEndpoints
{
    public const string TierHeader = "X-Image-Tier";

    public static IEndpointRouteBuilder MapImageEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/images/{**blobId}", Serve);
        return app;
    }

    private static async Task<IResult> Serve(
        string blobId,
        string? context,
        HttpContext http,
        PhotoDbContext db,
        IBlobStorageService blobs,
        IImageRenderer renderer,
        IConfiguration config,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(blobId)) return Results.NotFound();
        var id = new BlobId(blobId);

        var image = await (from v in db.WorkVersions
                           join w in db.Works on v.WorkId equals w.Id
                           join u in db.Users on w.OwnerId equals u.Id
                           where v.MasterId == id || v.ThumbnailId == id
                           select new
                           {
                               Version = v,
                               Work = w,
                               Owner = u,
                               IsCurrent = !db.WorkVersions.Any(later => later.WorkId == w.Id && later.Number > v.Number),
                           }).FirstOrDefaultAsync(ct);
        if (image is null) return Results.NotFound();

        var viewer = await PostViewer.FromAsync(http, db, ct);
        var exhibitedCurrent = image.Work.Exhibit is not null && image.IsCurrent;
        var isOwner = viewer.MemberId is { } me && image.Work.OwnerId == me;

        var visible = isOwner || exhibitedCurrent
            || await db.Posts.Where(p => p.VersionId == image.Version.Id).OpenableBy(db, viewer).AnyAsync(ct);
        if (!visible) return Results.NotFound();

        var galleryContext = context == "gallery" && exhibitedCurrent;
        var tier = TierFor(image.Version.ThumbnailId == id, viewer.IsGuest, galleryContext, image.Owner);
        if (tier is null) return Results.NotFound();

        var source = tier == ImageTier.Thumbnail ? image.Version.ThumbnailId : image.Version.MasterId;
        await using var stored = await blobs.OpenReadAsync(source, ct);
        if (stored is null) return Results.NotFound();

        var siteUrl = config["ImageServing:SiteUrl"] ?? "talovyn.com";
        var watermark = $"© {image.Owner.DisplayName.Value} · {siteUrl} · {DateTime.UtcNow:yyyy-MM-dd}";
        var bytes = await renderer.RenderAsync(stored, tier, watermark, ct);

        http.Response.Headers[TierHeader] = tier.Name;
        http.Response.Headers.CacheControl = viewer.IsGuest ? "public, max-age=300" : "private, max-age=300";
        return Results.File(bytes, "image/jpeg");
    }

    /// <summary>The tier to serve, or null when this caller may not have the image asked for.</summary>
    private static ImageTier? TierFor(bool askedForThumbnail, bool guest, bool galleryContext, AppUser owner)
    {
        if (askedForThumbnail) return ImageTier.Thumbnail;
        if (!guest) return galleryContext ? ImageTier.Full : ImageTier.Medium;
        // Full resolution is never returned to unauthenticated callers.
        return galleryContext && owner.IsPaidTier ? ImageTier.Medium : null;
    }
}
