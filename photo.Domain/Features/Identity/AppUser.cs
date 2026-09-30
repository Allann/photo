using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Identity;

public abstract class AppUser
{
    public MemberId Id { get; private set; } = null!;
    public string Email { get; private set; } = string.Empty;
    public Alias DisplayName { get; protected set; } = null!;
    public string? EditingSoftwarePreference { get; protected set; }
    public UtcTimestamp CreatedAt { get; private set; } = null!;

    // Persisted as nullable columns; exposed only through Tier.
    private DateTime? _paidTierSince;
    private DateTime? _paidTierEndedAt;
    private DateTime? _paidTierRequestedAt;

    public MemberTier Tier => _paidTierSince is { } since
        ? new PaidTier(Utc(since))
        : new FreeTier(_paidTierEndedAt is { } ended ? Utc(ended) : null,
            _paidTierRequestedAt is { } requested ? Utc(requested) : null);

    private static UtcTimestamp Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    public bool IsPaidTier => Tier is PaidTier;

    /// <summary>Grants the Paid Tier. Idempotent: an existing Paid Tier keeps its start time.</summary>
    public void GrantPaidTier(UtcTimestamp now)
    {
        if (_paidTierSince is not null) return;
        _paidTierSince = now.Value;
        _paidTierRequestedAt = null;
    }

    /// <summary>
    /// Asks the Site Admin for the Paid Tier (until billing exists, ADR-0005). Only a Free Tier Member can ask;
    /// asking again keeps the first request's time. Granting the Paid Tier closes the request.
    /// </summary>
    public void RequestPaidTier(UtcTimestamp now)
    {
        if (_paidTierSince is not null) throw new InvalidOperationException("The Member already has the Paid Tier.");
        _paidTierRequestedAt ??= now.Value;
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

    public DeletedMember Delete() => DeletedMember.From(this);
}

public sealed class MemberPendingDeletion : AppUser
{
    private MemberPendingDeletion() { }

    internal MemberPendingDeletion(MemberId id, string email, Alias displayName,
        string? editingSoftwarePreference, UtcTimestamp createdAt)
        : base(id, email, displayName, editingSoftwarePreference, createdAt) { }

    public DeletedMember Delete() => DeletedMember.From(this);
}

/// <summary>
/// What remains of a Member after Account Deletion: no email, alias or preferences, only an identity that
/// anonymised Critiques, Appreciation and any kept Posts point at, shown as <see cref="ShownAs"/>.
/// Terminal: it cannot sign in, change, or be restored.
/// </summary>
public sealed class DeletedMember : AppUser
{
    public const string ShownAs = "Deleted member";

    private DeletedMember() { }

    private DeletedMember(MemberId id, UtcTimestamp createdAt)
        : base(id, $"{id.Id:N}@deleted.invalid", new Alias(ShownAs), null, createdAt) { }

    internal static DeletedMember From(AppUser member) => new(member.Id, member.CreatedAt);
}
