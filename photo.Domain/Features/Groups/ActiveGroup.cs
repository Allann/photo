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

    public DormantGroup MarkDormant(DateOnly dormantSince) =>
        new DormantGroup(Id, Name, MemberThreshold, CreatedBy, CreatedAt, dormantSince);
}
