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

    private Post() { }

    /// <summary>
    /// Posts one Version of the Member's own Work to an Active Group. Membership is checked by the caller.
    /// </summary>
    public static Post Create(
        Work work,
        VersionId versionId,
        Group group,
        MemberId author,
        bool ownerApproved,
        bool critiqueRequested,
        UtcTimestamp now)
    {
        if (!work.IsOwnedBy(author))
            throw new PostRejectedException("A Member can only Post their own Work.");
        if (work.Versions.All(v => v.Id != versionId))
            throw new PostRejectedException("That Version does not belong to this Work.");
        if (group is not ActiveGroup)
            throw new PostRejectedException("Only Active Groups accept new Posts.");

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
        };
    }
}

public sealed class PostRejectedException(string message) : Exception(message);
