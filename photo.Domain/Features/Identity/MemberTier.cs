using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Identity;

/// <summary>
/// A Member's tier. Until billing exists the Site Admin grants and removes the Paid Tier by hand.
/// </summary>
public abstract record MemberTier
{
    private protected MemberTier() { }

    public abstract string Name { get; }
}

/// <summary>
/// The default tier. <see cref="PaidTierEndedAt"/> records when a previous Paid Tier ended,
/// which later drives the 30-day grace period and Group Admin loss.
/// </summary>
/// <param name="PaidTierRequestedAt">When the Member asked the Site Admin for the Paid Tier, while that request is open.</param>
public sealed record FreeTier(UtcTimestamp? PaidTierEndedAt, UtcTimestamp? PaidTierRequestedAt = null) : MemberTier
{
    public override string Name => "Free";
}

public sealed record PaidTier(UtcTimestamp Since) : MemberTier
{
    public override string Name => "Paid";
}
