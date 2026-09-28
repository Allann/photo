using photo.Api.Features.Works;

namespace photo.Api.Features.Posts;

/// <summary>Posts one Version of the Member's Work; <see cref="VersionId"/> defaults to the current Version.</summary>
public sealed record CreatePostRequest(Guid WorkId, Guid? VersionId, bool OwnerApproved, bool CritiqueRequested);

/// <summary>A Post with its Version's EXIF and Version Note, and its Work's Shooting Context.</summary>
public sealed record PostResponse(
    Guid Id,
    Guid MemberId,
    string MemberAlias,
    Guid GroupId,
    string GroupName,
    Guid WorkId,
    Guid VersionId,
    int VersionNumber,
    string MasterId,
    string ThumbnailId,
    string? ShootingContext,
    string? VersionNote,
    bool CritiqueRequested,
    bool OwnerApproved,
    int AppreciationCount,
    bool AppreciatedByViewer,
    int CritiqueCount,
    ExifResponse Exif,
    DateTime PostedAt);
