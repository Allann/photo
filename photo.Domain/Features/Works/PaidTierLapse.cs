using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Works;

/// <summary>
/// What happens to a Member Gallery when the Paid Tier ends. Nothing is ever deleted: for 30 days the
/// gallery is unchanged while the Member renews or picks the Works to keep; after that, only the
/// Free Tier limit of Works stays Exhibited and Series are hidden until the Member renews.
/// </summary>
public static class PaidTierLapse
{
    public static readonly TimeSpan GracePeriod = TimeSpan.FromDays(30);

    /// <summary>When the grace period ends, or null when the Member has no lapsed Paid Tier.</summary>
    public static UtcTimestamp? GraceEndsAt(MemberTier tier) =>
        tier is FreeTier { PaidTierEndedAt: { } ended } ? new UtcTimestamp(ended.Value + GracePeriod) : null;

    public static bool InGrace(MemberTier tier, UtcTimestamp now) =>
        GraceEndsAt(tier) is { } ends && now.Value < ends.Value;

    public static bool GraceOver(MemberTier tier, UtcTimestamp now) =>
        GraceEndsAt(tier) is { } ends && now.Value >= ends.Value;

    /// <summary>Series are shown on the Paid Tier and during the grace period, and hidden (not deleted) otherwise.</summary>
    public static bool ShowsSeries(MemberTier tier, UtcTimestamp now) => tier is PaidTier || InGrace(tier, now);

    /// <summary>
    /// Applies an expired lapse to the Member's Exhibited Works: the Works they chose to keep stay Exhibited,
    /// topped up from the front of the gallery order to the Free Tier limit, and the rest are suspended.
    /// Returns the suspended Works. Safe to run again: once within the limit, nothing changes.
    /// </summary>
    public static IReadOnlyList<Work> Apply(IReadOnlyCollection<Work> exhibited)
    {
        var inOrder = exhibited
            .Where(w => w.Exhibit is not null)
            .OrderBy(w => w.Exhibit!.Position)
            .ThenBy(w => w.Exhibit!.Since.Value)
            .ToList();
        if (inOrder.Count <= ExhibitLimit.FreeTier) return [];

        var kept = inOrder.Where(w => w.KeepAfterLapse).Take(ExhibitLimit.FreeTier).ToList();
        kept.AddRange(inOrder.Where(w => !kept.Contains(w)).Take(ExhibitLimit.FreeTier - kept.Count));

        var suspended = inOrder.Where(w => !kept.Contains(w)).ToList();
        foreach (var work in suspended) work.SuspendExhibit();
        foreach (var work in kept) work.ChooseToKeepAfterLapse(false);
        return suspended;
    }
}
