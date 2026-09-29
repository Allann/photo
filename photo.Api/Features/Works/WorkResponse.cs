using photo.Domain.Features.ImageIngest;
using photo.Domain.Features.Works;

namespace photo.Api.Features.Works;

public sealed record ExifResponse(
    string? ShutterSpeed,
    string? Aperture,
    int? Iso,
    string? FocalLength,
    string? Make,
    string? Model,
    DateTime? DateShot)
{
    public static ExifResponse From(ExifSummary exif) =>
        new(exif.ShutterSpeed, exif.Aperture, exif.Iso, exif.FocalLength, exif.Make, exif.Model, exif.DateShot);
}

public sealed record VersionResponse(
    Guid Id,
    int Number,
    string MasterId,
    string ThumbnailId,
    ExifResponse Exif,
    string? Note,
    DateTime CreatedAt)
{
    public static VersionResponse From(WorkVersion v) =>
        new(v.Id.Id, v.Number, v.MasterId.Value, v.ThumbnailId.Value, ExifResponse.From(v.Exif), v.Note?.Value, v.CreatedAt.Value);
}

/// <summary>
/// A Work as its owner sees it in the Studio. <see cref="SharedVersionId"/> is set when Desktop added a Version
/// with a share key: the Version that key created (it may no longer be the current one).
/// </summary>
public sealed record WorkResponse(
    Guid Id,
    Guid OwnerId,
    string? ShootingContext,
    bool Exhibited,
    int? GalleryPosition,
    int PostCount,
    VersionResponse CurrentVersion,
    IReadOnlyList<VersionResponse> Versions,
    int NextVersionNumber,
    DateTime CreatedAt,
    Guid? SharedVersionId = null)
{
    public static WorkResponse From(Work work, int postCount = 0, Guid? shareKey = null) =>
        new(work.Id.Id,
            work.OwnerId.Id,
            work.ShootingContext?.Value,
            work.Exhibit is not null,
            work.Exhibit?.Position,
            postCount,
            VersionResponse.From(work.CurrentVersion),
            work.Versions.Select(VersionResponse.From).ToList(),
            work.NextVersionNumber,
            work.CreatedAt.Value,
            shareKey is { } key ? work.VersionSharedWith(key)?.Id.Id : null);
}

/// <summary>A Group a Version is Posted in, among those the Member still belongs to.</summary>
public sealed record PostedGroupResponse(Guid GroupId, string GroupName);

public sealed record VersionStatusResponse(Guid VersionId, int Posts, int Critiques, IReadOnlyList<PostedGroupResponse> Groups);

/// <summary>A Work's hosted status as Talovyn Desktop reads it back (ADR-0009).</summary>
public sealed record WorkStatusResponse(Guid WorkId, bool Exhibited, IReadOnlyList<VersionStatusResponse> Versions);

public sealed record UpdateWorkRequest(string? ShootingContext);

public sealed record GroupDeletionCostResponse(Guid GroupId, string GroupName, int Posts, int Critiques);

/// <summary>
/// What a deletion takes with it, shown to the owner before they confirm. <see cref="DeletesWork"/> is true
/// when deleting a Work's only Version, which deletes the Work too.
/// </summary>
public sealed record DeletionCostResponse(
    int Versions,
    int Posts,
    int Critiques,
    int Appreciations,
    IReadOnlyList<GroupDeletionCostResponse> Groups,
    bool DeletesWork);
