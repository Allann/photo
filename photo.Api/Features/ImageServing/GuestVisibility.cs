using Microsoft.EntityFrameworkCore;
using photo.Domain.Features.Works;
using photo.Infrastructure.Data;

namespace photo.Api.Features.ImageServing;

/// <summary>
/// Whether a guest may see a Version: its Work is Exhibited, or the Version is in an Owner Approved Post.
/// </summary>
internal static class GuestVisibility
{
    public static async Task<bool> CanSeeVersionAsync(PhotoDbContext db, WorkId workId, VersionId versionId, CancellationToken ct)
    {
        if (await db.Posts.AnyAsync(p => p.VersionId == versionId && p.OwnerApproved, ct)) return true;

        // An Exhibited Work shows its current Version in the Member Gallery.
        var exhibited = await db.Works.AnyAsync(w => w.Id == workId && w.Exhibit != null, ct);
        if (!exhibited) return false;

        var current = await db.WorkVersions.Where(v => v.WorkId == workId).MaxAsync(v => v.Number, ct);
        return await db.WorkVersions.AnyAsync(v => v.Id == versionId && v.Number == current, ct);
    }
}
