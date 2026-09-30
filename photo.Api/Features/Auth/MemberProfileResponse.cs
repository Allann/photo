namespace photo.Api.Features.Auth;

public sealed record MemberProfileResponse(
    Guid Id,
    string Email,
    string Alias,
    string? EditingSoftwarePreference,
    string Tier,
    DateTime? PaidTierSince,
    DateTime? PaidTierEndedAt,
    int? ExhibitLimit,
    DateTime? PaidTierRequestedAt = null
);
