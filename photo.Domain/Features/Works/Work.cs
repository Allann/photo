using photo.Domain.Features.Identity;
using photo.Domain.Features.ImageIngest;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Works;

/// <summary>
/// A single photograph a Member has shared, owned by that Member and independent of any Group.
/// Holds an ordered history of Versions; the latest is the current Version.
/// </summary>
public sealed class Work
{
    public WorkId Id { get; private set; } = null!;
    public MemberId OwnerId { get; private set; } = null!;
    public ShootingContext? ShootingContext { get; private set; }
    public UtcTimestamp CreatedAt { get; private set; } = null!;

    /// <summary>
    /// The key Talovyn Desktop sends with a Share, so a retried upload returns this Work instead of creating
    /// a second one. Unique per owner; null for Works shared from the web.
    /// </summary>
    public Guid? ShareKey { get; private set; }

    /// <summary>Null while the Work appears only to its owner.</summary>
    public Exhibit? Exhibit { get; private set; }

    /// <summary>
    /// The Exhibit a Paid Tier lapse took away, kept so "Restore previous gallery" can bring it back.
    /// </summary>
    public Exhibit? SuspendedExhibit { get; private set; }

    /// <summary>The owner's pick, during a Paid Tier grace period, of a Work to keep Exhibited after it.</summary>
    public bool KeepAfterLapse { get; private set; }

    private readonly List<WorkVersion> _versions = [];
    public IReadOnlyList<WorkVersion> Versions => _versions.OrderBy(v => v.Number).ToList();
    public WorkVersion CurrentVersion => _versions.MaxBy(v => v.Number)!;

    /// <summary>The highest Version number ever issued, so a deleted Version's number is never reused.</summary>
    private int _lastVersionNumber;

    public int NextVersionNumber => Math.Max(_lastVersionNumber, _versions.Max(v => v.Number)) + 1;

    private Work() { }

    /// <summary>Shares a photo as a new Work with Version 1. A new Work is neither Exhibited nor Posted.</summary>
    public static Work Share(MemberId owner, IngestResult ingest, ShootingContext? shootingContext, UtcTimestamp now,
        Guid? shareKey = null)
    {
        var work = new Work
        {
            Id = new WorkId(Guid.NewGuid()),
            OwnerId = owner,
            ShootingContext = shootingContext,
            CreatedAt = now,
            ShareKey = shareKey,
            _lastVersionNumber = 1,
        };
        work._versions.Add(new WorkVersion(work.Id, 1, ingest, note: null, now));
        return work;
    }

    /// <summary>
    /// Adds a later Version, which becomes the current Version. Existing Posts keep theirs.
    /// Works are never merged automatically: the owner always chooses which Work a Version joins.
    /// </summary>
    public WorkVersion AddVersion(IngestResult ingest, VersionNote? note, UtcTimestamp now, Guid? shareKey = null)
    {
        _lastVersionNumber = NextVersionNumber;
        var version = new WorkVersion(Id, _lastVersionNumber, ingest, note, now, shareKey);
        _versions.Add(version);
        return version;
    }

    /// <summary>
    /// Deletes one Version; its Posts go with it (a database cascade). If it was the current Version, the
    /// previous one becomes current. The only Version cannot be removed this way: deleting it deletes the Work.
    /// </summary>
    public WorkVersion RemoveVersion(VersionId versionId)
    {
        var version = _versions.FirstOrDefault(v => v.Id == versionId)
            ?? throw new ArgumentException("That Version does not belong to this Work.", nameof(versionId));
        if (_versions.Count == 1)
            throw new InvalidOperationException("A Work's only Version cannot be removed; delete the Work instead.");

        _versions.Remove(version);
        return version;
    }

    /// <summary>The Version Desktop already added with this share key, if any.</summary>
    public WorkVersion? VersionSharedWith(Guid shareKey) => _versions.FirstOrDefault(v => v.ShareKey == shareKey);

    public bool IsOwnedBy(MemberId member) => OwnerId == member;

    public void UpdateShootingContext(ShootingContext? shootingContext) => ShootingContext = shootingContext;

    /// <summary>Exhibits the Work at the given gallery position. Already Exhibited Works keep their place.</summary>
    public void ExhibitAt(int position, UtcTimestamp now)
    {
        Exhibit ??= new Exhibit(position, now);
        SuspendedExhibit = null;
    }

    public void Unexhibit()
    {
        Exhibit = null;
        SuspendedExhibit = null;
        KeepAfterLapse = false;
    }

    public void ChooseToKeepAfterLapse(bool keep)
    {
        if (keep && Exhibit is null)
            throw new InvalidOperationException("Only an Exhibited Work can be kept Exhibited.");
        KeepAfterLapse = keep;
    }

    /// <summary>A Paid Tier lapse takes the Work out of the gallery, remembering where it was. Nothing is deleted.</summary>
    public void SuspendExhibit()
    {
        if (Exhibit is null) return;
        SuspendedExhibit = Exhibit;
        Exhibit = null;
        KeepAfterLapse = false;
    }

    /// <summary>Puts a Work the lapse took out back where it was.</summary>
    public void RestoreExhibit()
    {
        if (SuspendedExhibit is null) return;
        Exhibit = SuspendedExhibit;
        SuspendedExhibit = null;
    }

    public void MoveInGallery(int position) =>
        Exhibit = Exhibit is null
            ? throw new InvalidOperationException("Only an Exhibited Work has a gallery position.")
            : Exhibit with { Position = position };
}
