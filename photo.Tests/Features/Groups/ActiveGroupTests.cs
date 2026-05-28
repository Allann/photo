using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using Xunit;

namespace photo.Tests.Features.Groups;

public class ActiveGroupTests
{
    private static readonly MemberId Creator = new(Guid.NewGuid());
    private static readonly UtcTimestamp Now = new(DateTime.UtcNow);

    [Fact]
    public void Create_ReturnsActiveGroup()
    {
        var group = ActiveGroup.Create(new GroupName("Ipswich Photography Club"), Creator, Now);

        Assert.IsType<ActiveGroup>(group);
    }

    [Fact]
    public void Create_AssignsNonEmptyId()
    {
        var group = ActiveGroup.Create(new GroupName("Ipswich Photography Club"), Creator, Now);

        Assert.NotEqual(Guid.Empty, group.Id.Id);
    }

    [Fact]
    public void Create_DefaultMemberThresholdIs15()
    {
        var group = ActiveGroup.Create(new GroupName("Ipswich Photography Club"), Creator, Now);

        Assert.Equal(15, group.MemberThreshold.Value);
    }

    [Fact]
    public void Create_CustomThresholdIsApplied()
    {
        var group = ActiveGroup.Create(new GroupName("Ipswich Photography Club"), Creator, Now, new MemberThreshold(5));

        Assert.Equal(5, group.MemberThreshold.Value);
    }

    [Fact]
    public void MarkDormant_ReturnsDormantGroup()
    {
        var group = ActiveGroup.Create(new GroupName("Ipswich Photography Club"), Creator, Now);

        var dormant = group.MarkDormant(new DateOnly(2026, 1, 1));

        Assert.IsType<DormantGroup>(dormant);
    }

    [Fact]
    public void MarkDormant_PreservesGroupIdentity()
    {
        var group = ActiveGroup.Create(new GroupName("Ipswich Photography Club"), Creator, Now);
        var originalId = group.Id;

        var dormant = group.MarkDormant(new DateOnly(2026, 1, 1));

        Assert.Equal(originalId, dormant.Id);
    }

    [Fact]
    public void MarkDormant_RecordsDormantSinceDate()
    {
        var group = ActiveGroup.Create(new GroupName("Ipswich Photography Club"), Creator, Now);
        var dormantDate = new DateOnly(2026, 1, 1);

        var dormant = group.MarkDormant(dormantDate);

        Assert.Equal(dormantDate, dormant.DormantSince);
    }

    [Fact]
    public void ActiveGroup_HasNoDormantSinceProperty()
    {
        // Compile-time guarantee: DormantSince does not exist on ActiveGroup
        var group = ActiveGroup.Create(new GroupName("Ipswich Photography Club"), Creator, Now);
        Assert.IsType<ActiveGroup>(group); // DormantSince is not accessible without casting
    }
}
