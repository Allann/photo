using Microsoft.EntityFrameworkCore;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Works;
using photo.Infrastructure.Data;
using photo.Infrastructure.Features.Identity;
using photo.Infrastructure.Features.ImageIngest;

namespace photo.Api.Features.Members;

/// <summary>
/// Account Deletion (Australian Privacy Act 1988). Removes the Member's personal data and, by default, every
/// Work, Version, Series and Post they own. With <c>keepPosts</c>, each of their Posts stays in its Group,
/// anonymised and showing only its own Version: it is moved onto a Work of its own, so no gallery, thread or
/// other Version ties it back to the rest. Critiques and Appreciation they gave stay, anonymised.
/// </summary>
internal static class AccountDeletion
{
    public static async Task DeleteAsync(
        PhotoDbContext db,
        IBlobStorageService blobs,
        IKeycloakAdminService keycloak,
        ILogger logger,
        AppUser member,
        bool keepPosts,
        CancellationToken ct)
    {
        var id = member.Id;
        var now = new UtcTimestamp(DateTime.UtcNow);
        var deleted = member switch
        {
            ActiveMember active => active.Delete(),
            MemberPendingDeletion pending => pending.Delete(),
            _ => throw new InvalidOperationException("This account is already deleted."),
        };

        List<BlobId> images;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            var keptWorks = keepPosts ? await DetachKeptPostsAsync(db, id, now, ct) : [];

            var doomed = db.WorkVersions.Where(v => db.Works.Any(w => w.Id == v.WorkId && w.OwnerId == id && !keptWorks.Contains(w.Id)));
            images = (await doomed.Select(v => new { v.MasterId, v.ThumbnailId }).ToListAsync(ct))
                .SelectMany(v => new[] { v.MasterId, v.ThumbnailId })
                .ToList();

            // Deleting the Works takes their Versions and Posts, and with the Posts their Critiques,
            // Appreciation and Reports, through the database's cascades.
            await db.Works.Where(w => w.OwnerId == id && !keptWorks.Contains(w.Id)).ExecuteDeleteAsync(ct);
            await db.Series.Where(s => s.OwnerId == id).ExecuteDeleteAsync(ct);

            await db.GroupMemberships.Where(m => m.MemberId == id).ExecuteDeleteAsync(ct);
            await db.GroupAdmins.Where(a => a.MemberId == id).ExecuteDeleteAsync(ct);
            await db.LapsedGroupAdmins.Where(a => a.MemberId == id).ExecuteDeleteAsync(ct);
            await db.EventRsvps.Where(r => r.MemberId == id).ExecuteDeleteAsync(ct);
            await db.ShootInviteAnswers.Where(a => a.MemberId == id).ExecuteDeleteAsync(ct);
            await db.ShootInvites.Where(i => i.HostId == id).ExecuteDeleteAsync(ct);

            var exports = await db.DataExports.Where(e => e.MemberId == id && e.File != null).Select(e => e.File!.BlobId).ToListAsync(ct);
            images.AddRange(exports);
            await db.DataExports.Where(e => e.MemberId == id).ExecuteDeleteAsync(ct);

            await db.Database.ExecuteSqlAsync(
                $"""
                UPDATE app_user
                SET account_status = 'Deleted', email = {deleted.Email}, display_name = {deleted.DisplayName.Value},
                    editing_software = NULL, paid_tier_since = NULL, paid_tier_ended_at = NULL
                WHERE id = {id.Id}
                """, ct);

            await tx.CommitAsync(ct);
        }

        foreach (var image in images)
        {
            try { await blobs.DeleteAsync(image, ct); }
            catch (Exception ex) { logger.LogWarning(ex, "Could not delete {BlobId} of a deleted account", image.Value); }
        }

        // Ends their sessions; the token check rejects any access token still in circulation.
        try { await keycloak.DeleteUserAsync(id, ct); }
        catch (Exception ex) { logger.LogError(ex, "Could not delete Keycloak user {MemberId}; their tokens are still rejected", id.Id); }
    }

    /// <summary>Moves every Posted Version onto a new Work of its own with no Shooting Context or Version Note.</summary>
    private static async Task<List<WorkId>> DetachKeptPostsAsync(PhotoDbContext db, MemberId id, UtcTimestamp now, CancellationToken ct)
    {
        var postedVersions = await db.Posts.Where(p => p.AuthorId == id).Select(p => p.VersionId).Distinct().ToListAsync(ct);
        var kept = new List<WorkId>();

        foreach (var versionId in postedVersions)
        {
            var work = new WorkId(Guid.NewGuid());
            kept.Add(work);

            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO work (id, owner_id, created_at, keep_after_lapse, last_version_number) VALUES ({work.Id}, {id.Id}, {now.Value}, FALSE, 1)", ct);
            await db.Database.ExecuteSqlAsync(
                $"UPDATE work_version SET work_id = {work.Id}, number = 1, version_note = NULL WHERE id = {versionId.Id}", ct);
            await db.Database.ExecuteSqlAsync(
                $"UPDATE post SET work_id = {work.Id}, follows_version_number = NULL WHERE version_id = {versionId.Id}", ct);
        }

        return kept;
    }
}
