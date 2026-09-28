using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Works;

namespace photo.Domain.Features.Posts;

/// <summary>
/// A specific Version of a Work placed in one Group. A Post shows the same Version for its whole life;
/// deleting it removes it from the Group while the Work remains with its owner.
/// </summary>
public sealed class Post
{
    public PostId Id { get; private set; } = null!;
    public GroupId GroupId { get; private set; } = null!;
    public WorkId WorkId { get; private set; } = null!;
    public VersionId VersionId { get; private set; } = null!;
    public MemberId AuthorId { get; private set; } = null!;
    public bool OwnerApproved { get; private set; }
    public bool CritiqueRequested { get; private set; }
    public UtcTimestamp PostedAt { get; private set; } = null!;

    /// <summary>
    /// Set when this Post is a Follow-up: the Version number of the latest Post of the Work already in the Group.
    /// Kept as a number, not a link, so the Follow-up can still say "removed by owner" once that Post is gone.
    /// </summary>
    public int? FollowsVersionNumber { get; private set; }

    public bool IsFollowUp => FollowsVersionNumber is not null;

    /// <summary>Set while a Group Admin has pinned the Post to the top of its Group.</summary>
    public UtcTimestamp? PinnedAt { get; private set; }

    public void Pin(UtcTimestamp now) => PinnedAt ??= now;

    public void Unpin() => PinnedAt = null;

    private Post() { }

    /// <summary>
    /// Posts one Version of the Member's own Work to an Active Group. Membership is checked by the caller.
    /// <paramref name="postsOfWorkInGroup"/> are the Work's existing Posts in this Group: if there are any,
    /// the new Post is a Follow-up and must be of a later Version than all of them.
    /// </summary>
    public static Post Create(
        Work work,
        VersionId versionId,
        Group group,
        MemberId author,
        bool ownerApproved,
        bool critiqueRequested,
        UtcTimestamp now,
        IReadOnlyCollection<Post> postsOfWorkInGroup)
    {
        if (!work.IsOwnedBy(author))
            throw new PostRejectedException("A Member can only Post their own Work.");
        var version = work.Versions.FirstOrDefault(v => v.Id == versionId)
            ?? throw new PostRejectedException("That Version does not belong to this Work.");
        if (group is not ActiveGroup)
            throw new PostRejectedException("Only Active Groups accept new Posts.");
        if (postsOfWorkInGroup.Any(p => p.WorkId != work.Id || p.GroupId != group.Id))
            throw new ArgumentException("Only this Work's Posts in this Group can be given.", nameof(postsOfWorkInGroup));
        if (postsOfWorkInGroup.Any(p => p.VersionId == versionId))
            throw new DuplicatePostException($"Version {version.Number} is already Posted to this Group.");

        var postedNumbers = postsOfWorkInGroup
            .Select(p => work.Versions.FirstOrDefault(v => v.Id == p.VersionId)?.Number)
            .OfType<int>()
            .ToList();
        int? follows = postedNumbers.Count == 0 ? null : postedNumbers.Max();
        if (follows >= version.Number)
            throw new PostRejectedException(
                $"Version {follows} of this Work is already Posted here; only a later Version can be Posted as a Follow-up.");

        return new Post
        {
            Id = new PostId(Guid.NewGuid()),
            GroupId = group.Id,
            WorkId = work.Id,
            VersionId = versionId,
            AuthorId = author,
            OwnerApproved = ownerApproved,
            CritiqueRequested = critiqueRequested,
            PostedAt = now,
            FollowsVersionNumber = follows,
        };
    }
}

public class PostRejectedException(string message) : Exception(message);

/// <summary>The same Version cannot be Posted to the same Group twice.</summary>
public sealed class DuplicatePostException(string message) : PostRejectedException(message);
