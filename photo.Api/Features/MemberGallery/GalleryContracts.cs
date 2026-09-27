using photo.Api.Features.Works;

namespace photo.Api.Features.MemberGallery;

/// <summary>
/// One Exhibited Work at its current Version. <see cref="ImageId"/> is the image to show this caller:
/// the Master for signed-in Members, the Thumbnail for guests.
/// </summary>
public sealed record GalleryWorkResponse(
    Guid WorkId,
    int Position,
    Guid VersionId,
    int VersionNumber,
    string ThumbnailId,
    string ImageId,
    ExifResponse Exif,
    string? ShootingContext,
    DateTime ExhibitedAt);

public sealed record GalleryResponse(
    Guid MemberId,
    string Alias,
    int ExhibitedCount,
    int Page,
    int PageSize,
    IReadOnlyList<GalleryWorkResponse> Works);

public sealed record GalleryOrderRequest(IReadOnlyList<Guid> WorkIds);
