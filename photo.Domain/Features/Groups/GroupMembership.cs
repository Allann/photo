using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Groups;

/// <summary>A Member's explicit act of joining a Group.</summary>
public sealed class GroupMembership
{
    public GroupId GroupId { get; private set; } = null!;
    public MemberId MemberId { get; private set; } = null!;
    public UtcTimestamp JoinedAt { get; private set; } = null!;

    private GroupMembership() { }

    /// <summary>Archived Groups are read-only, so they cannot be joined.</summary>
    public static GroupMembership Join(Group group, MemberId member, UtcTimestamp now) =>
        group is ArchivedGroup
            ? throw new InvalidOperationException("An Archived Group cannot be joined.")
            : new GroupMembership { GroupId = group.Id, MemberId = member, JoinedAt = now };
}
