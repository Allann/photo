using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Shared;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Posts;
using photo.Domain.Features.Shared;
using photo.Infrastructure.Data;

namespace photo.Api.Features.Posts;

/// <summary>Who is looking at Posts: a guest, or a Member with or without the Paid Tier.</summary>
internal sealed record PostViewer(MemberId? MemberId, bool IsPaidTier)
{
    public static readonly PostViewer Guest = new(null, false);

    public bool IsGuest => MemberId is null;

    public static async Task<PostViewer> FromAsync(HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Guest;
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == memberId, ct);
        return new PostViewer(memberId, user?.IsPaidTier ?? false);
    }

    /// <summary>Whether the viewer sees the Work's whole progression rather than just the latest Post.</summary>
    public bool SeesProgressionOf(Post post) => IsPaidTier || (MemberId is { } id && post.AuthorId == id);
}

/// <summary>
/// Follow-up visibility. Once a Work has several Posts in a Group, the owner and Paid Tier Members can open
/// all of them; guests and Free Tier Members can open only the latest, plus earlier Posts they Critiqued.
/// Guests never see a Post without Owner Approval, and "latest" for a guest means the latest one they can see.
/// </summary>
internal static class FollowUpVisibility
{
    public static IQueryable<Post> OpenableBy(this IQueryable<Post> posts, PhotoDbContext db, PostViewer viewer)
    {
        if (viewer.IsPaidTier) return posts;

        // Posts of the same Work in the same Group with a higher Version number (Follow-ups are always later Versions).
        var later = viewer.IsGuest ? db.Posts.Where(q => q.OwnerApproved) : db.Posts;

        if (viewer.IsGuest)
            return posts.Where(p => p.OwnerApproved
                && !later.Any(q => q.WorkId == p.WorkId && q.GroupId == p.GroupId
                    && db.WorkVersions.Any(vq => vq.Id == q.VersionId
                        && db.WorkVersions.Any(vp => vp.Id == p.VersionId && vq.Number > vp.Number))));

        var member = viewer.MemberId!;
        return posts.Where(p =>
            p.AuthorId == member
            || db.Critiques.Any(c => c.PostId == p.Id && c.CriticId == member)
            || !later.Any(q => q.WorkId == p.WorkId && q.GroupId == p.GroupId
                && db.WorkVersions.Any(vq => vq.Id == q.VersionId
                    && db.WorkVersions.Any(vp => vp.Id == p.VersionId && vq.Number > vp.Number))));
    }

    public static Task<bool> CanOpenAsync(PhotoDbContext db, PostId id, PostViewer viewer, CancellationToken ct) =>
        db.Posts.Where(p => p.Id == id).OpenableBy(db, viewer).AnyAsync(ct);
}
