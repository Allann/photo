using photo.Api.Features.Critique;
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
    bool Pinned,
    int AppreciationCount,
    bool AppreciatedByViewer,
    int CritiqueCount,
    ExifResponse Exif,
    DateTime PostedAt);

/// <summary>Sent with 403 when a Member opens an earlier Post of a Follow-up without the Paid Tier.</summary>
public sealed record PaidTierRequiredResponse(Guid LatestPostId, string Message);

/// <summary>
/// One Post in a Work's Follow-up thread within a Group, as the viewer may see it. Images, note and
/// Critique scores (mean per criterion) are given only for Posts the viewer can open.
/// </summary>
public sealed record FollowUpEntryResponse(
    Guid? PostId,
    int VersionNumber,
    DateTime? PostedAt,
    bool Removed,
    bool CanOpen,
    bool CritiquedByViewer,
    string? ThumbnailId,
    string? MasterId,
    string? VersionNote,
    int? CritiqueCount,
    IReadOnlyList<CriterionAggregateResponse>? Scores);

/// <summary>
/// A Work's Posts in one Group, oldest Version first. <see cref="SeesProgression"/> is true for the owner and
/// Paid Tier Members, who can open every entry.
/// </summary>
public sealed record FollowUpThreadResponse(Guid LatestPostId, bool SeesProgression, IReadOnlyList<FollowUpEntryResponse> Posts);

/// <summary>A page of a taxonomy node's rolled-up feed, newest first.</summary>
public sealed record TaxonomyFeedResponse(
    string Slug,
    string Name,
    int Total,
    int Page,
    int PageSize,
    IReadOnlyList<PostResponse> Posts);
