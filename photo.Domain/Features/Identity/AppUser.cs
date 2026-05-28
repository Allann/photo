using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Identity;

public class AppUser
{
    public MemberId Id { get; private set; } = null!;
    public string Email { get; private set; } = string.Empty;
    public Alias DisplayName { get; private set; } = null!;
    public UtcTimestamp CreatedAt { get; private set; } = null!;

    private AppUser() { }

    public static AppUser Create(string email, Alias displayName, UtcTimestamp createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        return new AppUser
        {
            Id = new MemberId(Guid.NewGuid()),
            Email = email,
            DisplayName = displayName,
            CreatedAt = createdAt,
        };
    }
}
