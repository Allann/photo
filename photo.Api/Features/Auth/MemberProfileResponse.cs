namespace photo.Api.Features.Auth;

public sealed record MemberProfileResponse(
    Guid Id,
    string Email,
    string Alias,
    string? EditingSoftwarePreference
);
