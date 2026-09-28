using System.Reflection;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using Xunit;

namespace photo.Tests.Features.Groups;

public class GroupLifecycleDomainTests
{
    private static readonly MemberId Creator = new(Guid.NewGuid());
    private static readonly DateOnly Day0 = new(2030, 1, 1);

    private static ActiveGroup Group(int threshold = 3) =>
        ActiveGroup.Create(new GroupName("Lifecycle"), Creator, new UtcTimestamp(DateTime.UtcNow), new MemberThreshold(threshold));

    [Fact]
    public void AtThreshold_StaysActive_WithNoTimer()
    {
        var group = Group();

        Assert.Same(group, group.CheckMembership(3, Day0));
        Assert.Null(group.BelowThresholdSince);
    }

    [Fact]
    public void BelowThreshold_StartsTheTimer_AndTurnsDormantOnDay90()
    {
        var group = Group();

        group.CheckMembership(2, Day0);
        Assert.Same(group, group.CheckMembership(2, Day0.AddDays(89)));
        var dormant = Assert.IsType<DormantGroup>(group.CheckMembership(2, Day0.AddDays(90)));

        Assert.Equal(Day0.AddDays(90), dormant.DormantSince);
        Assert.Equal(group.Id, dormant.Id);
    }

    [Fact]
    public void Dormant_RecoversToActive_OnlyAtThreshold()
    {
        var dormant = Group().MarkDormant(Day0);

        Assert.Same(dormant, dormant.CheckMembership(2));
        Assert.IsType<ActiveGroup>(dormant.CheckMembership(3));
    }

    [Fact]
    public void ArchivedGroup_HasNoTransitions()
    {
        var transitions = typeof(ArchivedGroup)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => typeof(Group).IsAssignableFrom(m.ReturnType));

        Assert.Empty(transitions);
    }
}
