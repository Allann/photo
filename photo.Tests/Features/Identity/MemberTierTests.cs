using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using Xunit;

namespace photo.Tests.Features.Identity;

public class MemberTierTests
{
    private static readonly UtcTimestamp T0 = new(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    private static readonly UtcTimestamp T1 = new(new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));
    private static readonly UtcTimestamp T2 = new(new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));

    private static ActiveMember NewMember() =>
        AppUser.Register(new MemberId(Guid.NewGuid()), "a@example.com", new Alias("A"), T0);

    [Fact]
    public void NewMember_IsFreeTier_WithNoPaidHistory()
    {
        var tier = Assert.IsType<FreeTier>(NewMember().Tier);
        Assert.Null(tier.PaidTierEndedAt);
    }

    [Fact]
    public void GrantPaidTier_MakesMemberPaid()
    {
        var member = NewMember();

        member.GrantPaidTier(T1);

        Assert.Equal(new PaidTier(T1), member.Tier);
        Assert.True(member.IsPaidTier);
    }

    [Fact]
    public void GrantPaidTier_Twice_KeepsOriginalStart()
    {
        var member = NewMember();
        member.GrantPaidTier(T1);

        member.GrantPaidTier(T2);

        Assert.Equal(new PaidTier(T1), member.Tier);
    }

    [Fact]
    public void RemovePaidTier_RecordsWhenItEnded()
    {
        var member = NewMember();
        member.GrantPaidTier(T1);

        member.RemovePaidTier(T2);

        Assert.Equal(new FreeTier(T2), member.Tier);
        Assert.False(member.IsPaidTier);
    }

    [Fact]
    public void RequestPaidTier_IsOpenUntilGranted_AndKeepsTheFirstRequestTime()
    {
        var member = NewMember();

        member.RequestPaidTier(T1);
        member.RequestPaidTier(T2);
        Assert.Equal(new FreeTier(null, T1), member.Tier);

        member.GrantPaidTier(T2);
        member.RemovePaidTier(T2);
        Assert.Equal(new FreeTier(T2, null), member.Tier);
    }

    [Fact]
    public void RequestPaidTier_OnPaidTier_IsRefused()
    {
        var member = NewMember();
        member.GrantPaidTier(T1);

        Assert.Throws<InvalidOperationException>(() => member.RequestPaidTier(T2));
    }

    [Fact]
    public void RemovePaidTier_OnFreeTier_DoesNothing()
    {
        var member = NewMember();

        member.RemovePaidTier(T2);

        Assert.Equal(new FreeTier(null), member.Tier);
    }
}
