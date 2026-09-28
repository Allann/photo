using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Identity;

public record DataExportId(Guid Id)
{
    public Guid Id { get; init; } =
        Id != Guid.Empty ? Id
        : throw new ArgumentException("DataExportId must be a non-empty GUID.", nameof(Id));
}

/// <summary>The finished export file and when it was written.</summary>
public sealed record DataExportFile(BlobId BlobId, UtcTimestamp CompletedAt);

/// <summary>
/// A Member's request for a copy of all the personal data held about them (Australian Privacy Act 1988).
/// Generated in the background; <see cref="File"/> is null until the JSON is ready to download.
/// </summary>
public sealed class DataExport
{
    public DataExportId Id { get; private set; } = null!;
    public MemberId MemberId { get; private set; } = null!;
    public UtcTimestamp RequestedAt { get; private set; } = null!;
    public DataExportFile? File { get; private set; }

    public bool IsReady => File is not null;

    private DataExport() { }

    public static DataExport Request(MemberId member, UtcTimestamp now) =>
        new() { Id = new DataExportId(Guid.NewGuid()), MemberId = member, RequestedAt = now };

    public void Complete(BlobId file, UtcTimestamp now)
    {
        if (File is not null) throw new InvalidOperationException("The export is already complete.");
        File = new DataExportFile(file, now);
    }
}
