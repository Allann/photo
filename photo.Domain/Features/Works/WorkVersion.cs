using photo.Domain.Features.ImageIngest;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Works;

/// <summary>
/// One uploaded rendition of a Work (glossary: Version). Named WorkVersion to avoid clashing with System.Version.
/// </summary>
public sealed class WorkVersion
{
    public VersionId Id { get; private set; } = null!;
    public WorkId WorkId { get; private set; } = null!;
    public int Number { get; private set; }
    public BlobId MasterId { get; private set; } = null!;
    public BlobId ThumbnailId { get; private set; } = null!;
    public ExifSummary Exif { get; private set; } = null!;
    public VersionNote? Note { get; private set; }
    public UtcTimestamp CreatedAt { get; private set; } = null!;

    /// <summary>
    /// The key Talovyn Desktop sends when it Shares a file as this Version, so a retried upload returns the
    /// Work instead of adding a second Version. Unique within the Work; null for Versions added on the web.
    /// </summary>
    public Guid? ShareKey { get; private set; }

    private WorkVersion() { }

    internal WorkVersion(WorkId workId, int number, IngestResult ingest, VersionNote? note, UtcTimestamp createdAt,
        Guid? shareKey = null)
    {
        Id = new VersionId(Guid.NewGuid());
        WorkId = workId;
        Number = number;
        MasterId = ingest.MasterId;
        ThumbnailId = ingest.ThumbnailId;
        Exif = ingest.Exif;
        Note = note;
        CreatedAt = createdAt;
        ShareKey = shareKey;
    }
}
