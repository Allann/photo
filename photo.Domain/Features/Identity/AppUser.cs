using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Identity;

public abstract class AppUser
{
    public MemberId Id { get; private set; } = null!;
    public string Email { get; private set; } = string.Empty;
    public Alias DisplayName { get; protected set; } = null!;
    public string? EditingSoftwarePreference { get; protected set; }
    public UtcTimestamp CreatedAt { get; private set; } = null!;

    protected AppUser() { }

    protected AppUser(MemberId id, string email, Alias displayName,
        string? editingSoftwarePreference, UtcTimestamp createdAt)
    {
        Id = id;
        Email = email;
        DisplayName = displayName;
        EditingSoftwarePreference = editingSoftwarePreference;
        CreatedAt = createdAt;
    }

    public static ActiveMember Register(MemberId id, string email, Alias displayName, UtcTimestamp createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        return new ActiveMember(id, email, displayName, null, createdAt);
    }
}

public class ActiveMember : AppUser
{
    private ActiveMember() { }

    internal ActiveMember(MemberId id, string email, Alias displayName,
        string? editingSoftwarePreference, UtcTimestamp createdAt)
        : base(id, email, displayName, editingSoftwarePreference, createdAt) { }

    public void UpdateProfile(Alias displayName, string? editingSoftwarePreference)
    {
        DisplayName = displayName;
        EditingSoftwarePreference = editingSoftwarePreference;
    }

    public MemberPendingDeletion RequestDeletion() =>
        new(Id, Email, DisplayName, EditingSoftwarePreference, CreatedAt);
}

public sealed class MemberPendingDeletion : AppUser
{
    private MemberPendingDeletion() { }

    internal MemberPendingDeletion(MemberId id, string email, Alias displayName,
        string? editingSoftwarePreference, UtcTimestamp createdAt)
        : base(id, email, displayName, editingSoftwarePreference, createdAt) { }
}
