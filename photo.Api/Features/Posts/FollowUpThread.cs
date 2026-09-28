using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Critique;
using photo.Domain.Features.Posts;
using photo.Domain.Features.Shared;
using photo.Infrastructure.Data;

namespace photo.Api.Features.Posts;

/// <summary>A Work's Posts within one Group: the original Post and its Follow-ups.</summary>
internal static class FollowUpThread
{
    public static async Task<PostId> LatestPostIdAsync(PhotoDbContext db, Post post, CancellationToken ct) =>
        await (from p in db.Posts
               join v in db.WorkVersions on p.VersionId equals v.Id
               where p.WorkId == post.WorkId && p.GroupId == post.GroupId
               orderby v.Number descending
               select p.Id).FirstAsync(ct);

    public static async Task<FollowUpThreadResponse> BuildAsync(PhotoDbContext db, Post post, PostViewer viewer, CancellationToken ct)
    {
        var thread = db.Posts.Where(p => p.WorkId == post.WorkId && p.GroupId == post.GroupId);

        var all = await (from p in thread
                         join v in db.WorkVersions on p.VersionId equals v.Id
                         select new
                         {
                             p.Id,
                             p.OwnerApproved,
                             p.PostedAt,
                             p.FollowsVersionNumber,
                             v.Number,
                             ThumbnailId = v.ThumbnailId.Value,
                             MasterId = v.MasterId.Value,
                             Note = v.Note == null ? null : v.Note.Value,
                             Critiques = db.Critiques.Count(c => c.PostId == p.Id),
                         }).ToListAsync(ct);

        var openable = (await thread.OpenableBy(db, viewer).Select(p => p.Id).ToListAsync(ct)).ToHashSet();
        var critiqued = viewer.MemberId is { } member
            ? (await db.Critiques.Where(c => c.CriticId == member && thread.Any(p => p.Id == c.PostId))
                .Select(c => c.PostId).ToListAsync(ct)).ToHashSet()
            : [];

        var openIds = openable.ToList();
        var critiques = await db.Critiques.Where(c => openIds.Contains(c.PostId)).ToListAsync(ct);
        var criteria = await db.CritiqueCriteria.ToDictionaryAsync(c => c.Code, ct);
        var scores = critiques.GroupBy(c => c.PostId)
            .ToDictionary(g => g.Key, g => CritiqueEndpoints.MeanPerCriterion(g, criteria));

        // Guests never learn about Posts without Owner Approval, not even as gaps.
        var visible = viewer.IsGuest ? all.Where(p => p.OwnerApproved).ToList() : all;

        var entries = visible
            .Select(p => openable.Contains(p.Id)
                ? new FollowUpEntryResponse(p.Id.Id, p.Number, p.PostedAt.Value, false, true,
                    critiqued.Contains(p.Id), p.ThumbnailId, p.MasterId, p.Note, p.Critiques, scores.GetValueOrDefault(p.Id) ?? [])
                : new FollowUpEntryResponse(p.Id.Id, p.Number, p.PostedAt.Value, false, false,
                    critiqued.Contains(p.Id), null, null, null, null, null))
            .ToList();

        // A Follow-up records which Version it followed; if that Post is gone, the owner removed it.
        var present = all.Select(p => p.Number).ToHashSet();
        var removed = all
            .Select(p => p.FollowsVersionNumber)
            .OfType<int>()
            .Where(n => !present.Contains(n))
            .Distinct()
            .Select(n => new FollowUpEntryResponse(null, n, null, true, false, false, null, null, null, null, null));

        var ordered = entries.Concat(removed).OrderBy(e => e.VersionNumber).ToList();
        var latest = ordered.Last(e => !e.Removed);

        return new FollowUpThreadResponse(latest.PostId!.Value, viewer.SeesProgressionOf(post), ordered);
    }
}
