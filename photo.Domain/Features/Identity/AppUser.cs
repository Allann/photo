using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Identity;

public abstract class AppUser
{
    public MemberId Id { get; private set; } = null!;
    public string Email { get; private set; } = string.Empty;
    public Alias DisplayName { get; protected set; } = null!;
    public string? EditingSoftwarePreference { get; protected set; }
    public UtcTimestamp CreatedAt { get; private set; } = null!;

    // Persisted as two nullable columns; exposed only through Tier.
    private DateTime? _paidTierSince;
    private DateTime? _paidTierEndedAt;

    public MemberTier Tier => _paidTierSince is { } since
        ? new PaidTier(new UtcTimestamp(DateTime.SpecifyKind(since, DateTimeKind.Utc)))
        : new FreeTier(_paidTierEndedAt is { } ended
            ? new UtcTimestamp(DateTime.SpecifyKind(ended, DateTimeKind.Utc))
            : null);

    public bool IsPaidTier => Tier is PaidTier;

    /// <summary>Grants the Paid Tier. Idempotent: an existing Paid Tier keeps its start time.</summary>
    public void GrantPaidTier(UtcTimestamp now)
    {
        if (_paidTierSince is not null) return;
        _paidTierSince = now.Value;
    }

    /// <summary>Ends the Paid Tier and records when it ended. Idempotent on the Free Tier.</summary>
    public void RemovePaidTier(UtcTimestamp now)
    {
        if (_paidTierSince is null) return;
        _paidTierSince = null;
        _paidTierEndedAt = now.Value;
    }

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
