using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Groups;

/// <summary>
/// A Paid Tier Member appointed by the Site Admin to moderate one Group (ADR-0010). The appointment ends
/// the moment their Paid Tier ends and is not restored on renewal.
/// </summary>
public sealed class GroupAdmin
{
    public GroupId GroupId { get; private set; } = null!;
    public MemberId MemberId { get; private set; } = null!;
    public UtcTimestamp AppointedAt { get; private set; } = null!;

    private GroupAdmin() { }

    public static GroupAdmin Appoint(Group group, AppUser member, UtcTimestamp now)
    {
        if (!member.IsPaidTier)
            throw new GroupAdminRejectedException("Only Paid Tier Members can be appointed Group Admin.");
        if (group is ArchivedGroup)
            throw new GroupAdminRejectedException("An Archived Group has no Group Admins.");
        return new GroupAdmin { GroupId = group.Id, MemberId = member.Id, AppointedAt = now };
    }

    /// <summary>Ends the appointment because the Member's Paid Tier ended, recording it for the Site Admin.</summary>
    public LapsedGroupAdmin Lapse(UtcTimestamp now) => new(GroupId, MemberId, now);
}

/// <summary>
/// A Group Admin appointment that ended with the Member's Paid Tier. When the Member renews, the Site Admin
/// is shown it with a one-step re-appoint; renewing never restores the role by itself.
/// </summary>
public sealed record LapsedGroupAdmin(GroupId GroupId, MemberId MemberId, UtcTimestamp LapsedAt);

public sealed class GroupAdminRejectedException(string message) : Exception(message);
