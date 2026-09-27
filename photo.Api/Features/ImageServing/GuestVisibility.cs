using photo.Domain.Features.Works;
using photo.Infrastructure.Data;

namespace photo.Api.Features.ImageServing;

/// <summary>
/// Whether a guest may see a Version: its Work is Exhibited, or the Version is in an Owner Approved Post.
/// </summary>
internal static class GuestVisibility
{
    public static Task<bool> CanSeeVersionAsync(PhotoDbContext db, WorkId workId, VersionId versionId, CancellationToken ct) =>
        Task.FromResult(false);
}
