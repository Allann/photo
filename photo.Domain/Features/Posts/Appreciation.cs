using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Posts;

/// <summary>A Member's simple acknowledgement of a Post. No criteria, no scores; at most one per Member per Post.</summary>
public sealed class Appreciation
{
    public PostId PostId { get; private set; } = null!;
    public MemberId MemberId { get; private set; } = null!;
    public UtcTimestamp GivenAt { get; private set; } = null!;

    private Appreciation() { }

    /// <summary>Archived Groups are read-only, so their Posts cannot receive new Appreciation.</summary>
    public static Appreciation Give(Post post, Group group, MemberId member, UtcTimestamp now) =>
        group is ArchivedGroup
            ? throw new InvalidOperationException("Posts in an Archived Group cannot be Appreciated.")
            : new Appreciation { PostId = post.Id, MemberId = member, GivenAt = now };
}
