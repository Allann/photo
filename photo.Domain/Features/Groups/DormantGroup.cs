using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Groups;

public class DormantGroup : Group
{
    public DateOnly DormantSince { get; private set; }

    private DormantGroup() { }

    internal DormantGroup(GroupId id, GroupName name, MemberThreshold threshold, MemberId createdBy, UtcTimestamp createdAt, DateOnly dormantSince)
        : base(id, name, threshold, createdBy, createdAt)
    {
        DormantSince = dormantSince;
    }

    public void Rename(GroupName name) => SetName(name);

    public ActiveGroup Reactivate() =>
        new ActiveGroup(Id, Name, MemberThreshold, CreatedBy, CreatedAt);

    /// <summary>The daily lifecycle check: a Dormant Group whose membership recovers becomes Active again.</summary>
    public Group CheckMembership(int memberCount) =>
        memberCount >= MemberThreshold.Value ? Reactivate() : this;

    public ArchivedGroup Archive(MemberId archivedBy, UtcTimestamp archivedAt) =>
        new ArchivedGroup(Id, Name, MemberThreshold, CreatedBy, CreatedAt, DormantSince, archivedBy, archivedAt);
}
