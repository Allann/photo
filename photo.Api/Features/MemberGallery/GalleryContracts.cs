using photo.Api.Features.Works;
using photo.Domain.Features.Works;

namespace photo.Api.Features.MemberGallery;

/// <summary>
/// One Exhibited Work at its current Version. <see cref="ImageId"/> is the image to request, with
/// <c>?context=gallery</c>, for this caller: the Master for signed-in Members (served at full resolution)
/// and for guests of a Paid Tier owner (served at medium); otherwise the Thumbnail.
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
    DateTime ExhibitedAt)
{
    public static GalleryWorkResponse From(Work work, bool signedIn, bool ownerIsPaidTier)
    {
        var v = work.CurrentVersion;
        return new GalleryWorkResponse(
            work.Id.Id,
            work.Exhibit!.Position,
            v.Id.Id,
            v.Number,
            v.ThumbnailId.Value,
            signedIn || ownerIsPaidTier ? v.MasterId.Value : v.ThumbnailId.Value,
            ExifResponse.From(v.Exif),
            work.ShootingContext?.Value,
            work.Exhibit.Since.Value);
    }
}

public sealed record GalleryResponse(
    Guid MemberId,
    string Alias,
    int ExhibitedCount,
    int Page,
    int PageSize,
    IReadOnlyList<GalleryWorkResponse> Works);

/// <summary>
/// A recent Work from a Member Gallery for surfaces that introduce Talovyn's public community.
/// A Community Gallery never exposes a Master image: guests receive only the Work's Thumbnail.
/// </summary>
public sealed record CommunityGalleryWorkResponse(
    Guid MemberId,
    string MemberAlias,
    Guid WorkId,
    string ThumbnailId,
    DateTime ExhibitedAt);

public sealed record CommunityGalleryResponse(IReadOnlyList<CommunityGalleryWorkResponse> Works);

public sealed record GalleryOrderRequest(IReadOnlyList<Guid> WorkIds);

public sealed record CreateSeriesRequest(string Name, string? Description);

/// <summary>Null leaves a field unchanged; an empty Description clears it.</summary>
public sealed record UpdateSeriesRequest(string? Name, string? Description);

/// <summary>The Works in the Series, in order. Each must be one of the owner's Exhibited Works.</summary>
public sealed record SeriesWorksRequest(IReadOnlyList<Guid> WorkIds);

/// <summary>Must list each of the Member's Series exactly once.</summary>
public sealed record SeriesOrderRequest(IReadOnlyList<Guid> SeriesIds);

/// <summary>A Series as its owner manages it in the Studio.</summary>
public sealed record SeriesResponse(Guid Id, string Name, string? Description, int Position, IReadOnlyList<Guid> WorkIds)
{
    public static SeriesResponse From(Series s) =>
        new(s.Id.Id, s.Name.Value, s.Description?.Value, s.Position, s.Entries.Select(e => e.WorkId.Id).ToList());
}

/// <summary>A Series as the Member Gallery shows it, with its Works in order.</summary>
public sealed record GallerySeriesResponse(Guid Id, string Name, string? Description, IReadOnlyList<GalleryWorkResponse> Works);
