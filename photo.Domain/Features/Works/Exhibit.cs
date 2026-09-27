using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Works;

/// <summary>
/// A Work's place in its owner's Member Gallery. Exhibiting is the owner's consent for anyone,
/// including guests, to view the Work there.
/// </summary>
public sealed record Exhibit(int Position, UtcTimestamp Since);

public static class ExhibitLimit
{
    public const int FreeTier = 10;

    /// <summary>How many Works a Member may Exhibit; null means unlimited. Versions do not count separately.</summary>
    public static int? For(MemberTier tier) => tier is PaidTier ? null : FreeTier;

    public static bool AllowsAnother(MemberTier tier, int currentlyExhibited) =>
        For(tier) is not { } limit || currentlyExhibited < limit;
}
