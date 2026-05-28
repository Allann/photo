using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Groups;

public class ArchivedGroup : Group
{
    public DateOnly DormantSince { get; private set; }
    public MemberId ArchivedBy { get; private set; } = null!;
    public UtcTimestamp ArchivedAt { get; private set; } = null!;

    private ArchivedGroup() { }

    internal ArchivedGroup(GroupId id, GroupName name, MemberThreshold threshold, MemberId createdBy, UtcTimestamp createdAt,
        DateOnly dormantSince, MemberId archivedBy, UtcTimestamp archivedAt)
        : base(id, name, threshold, createdBy, createdAt)
    {
        DormantSince = dormantSince;
        ArchivedBy = archivedBy;
        ArchivedAt = archivedAt;
    }
}
