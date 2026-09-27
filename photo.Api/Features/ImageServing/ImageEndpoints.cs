using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Shared;
using photo.Domain.Features.Shared;
using photo.Infrastructure.Data;
using photo.Infrastructure.Features.ImageIngest;

namespace photo.Api.Features.ImageServing;

/// <summary>
/// Interim image delivery until #11 (visible watermark, medium tier) lands. It enforces the
/// public-visibility gate but serves the stored Master or Thumbnail as-is:
/// - signed-in Members may fetch any stored image;
/// - guests may fetch Thumbnails only, and only when a guest may see the Version.
/// </summary>
public static class ImageEndpoints
{
    public static IEndpointRouteBuilder MapImageEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/images/{**blobId}", Serve);
        return app;
    }

    private static async Task<IResult> Serve(
        string blobId,
        HttpContext context,
        PhotoDbContext db,
        IBlobStorageService blobs,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(blobId)) return Results.NotFound();
        var id = new BlobId(blobId);

        var version = await db.WorkVersions
            .Where(v => v.MasterId == id || v.ThumbnailId == id)
            .Select(v => new { v.Id, v.WorkId, IsThumbnail = v.ThumbnailId == id })
            .FirstOrDefaultAsync(ct);
        if (version is null) return Results.NotFound();

        var signedIn = context.GetMemberId() is not null;
        if (!signedIn)
        {
            // Full resolution is never returned to unauthenticated callers.
            if (!version.IsThumbnail) return Results.NotFound();
            if (!await GuestVisibility.CanSeeVersionAsync(db, version.WorkId, version.Id, ct))
                return Results.NotFound();
        }

        var stream = await blobs.OpenReadAsync(id, ct);
        if (stream is null) return Results.NotFound();

        context.Response.Headers.CacheControl = signedIn ? "private, max-age=300" : "public, max-age=300";
        return Results.Stream(stream, "image/jpeg");
    }
}
