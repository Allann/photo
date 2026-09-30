using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Groups;

public class ActiveGroup : Group
{
    private ActiveGroup() { }

    internal ActiveGroup(GroupId id, GroupName name, MemberThreshold threshold, MemberId createdBy, UtcTimestamp createdAt)
        : base(id, name, threshold, createdBy, createdAt) { }

    public static ActiveGroup Create(GroupName name, MemberId createdBy, UtcTimestamp createdAt, MemberThreshold? threshold = null) =>
        new ActiveGroup(new GroupId(Guid.NewGuid()), name, threshold ?? new MemberThreshold(15), createdBy, createdAt);

    /// <summary>The first day of the current run below the member threshold; null while at or above it.</summary>
    public DateOnly? BelowThresholdSince { get; private set; }

    public void Rename(GroupName name) => SetName(name);

    public DormantGroup MarkDormant(DateOnly dormantSince) =>
        new DormantGroup(Id, Name, MemberThreshold, CreatedBy, CreatedAt, dormantSince);

    /// <summary>
    /// The daily lifecycle check. A Group below its member threshold for <see cref="DormancyDuration.Default"/>
    /// consecutive days becomes Dormant; rising back to the threshold resets the timer.
    /// Returns this Group, or the Dormant Group it became.
    /// </summary>
    public Group CheckMembership(int memberCount, DateOnly today)
    {
        if (memberCount >= MemberThreshold.Value)
        {
            BelowThresholdSince = null;
            return this;
        }

        BelowThresholdSince ??= today;
        return today.DayNumber - BelowThresholdSince.Value.DayNumber >= DormancyDuration.Default.Days
            ? MarkDormant(today)
            : this;
    }
}
