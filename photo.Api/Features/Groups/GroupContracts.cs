namespace photo.Api.Features.Groups;

public sealed record CreateGroupRequest(string Name, IReadOnlyList<Guid> TaxonomyNodeIds, int? MemberThreshold);

public sealed record RenameGroupRequest(string Name);

public sealed record LinkTaxonomyNodeRequest(Guid TaxonomyNodeId);

/// <summary>
/// <see cref="CanModerate"/> is true, on a single Group's response, when the caller is its Group Admin or the Site Admin.
/// </summary>
public sealed record GroupResponse(
    Guid Id,
    string Name,
    string Status,
    int MemberCount,
    string TaxonomyPath,
    IReadOnlyList<Guid> TaxonomyNodeIds,
    bool IsMember,
    bool CanModerate = false);

public sealed record GroupMemberResponse(Guid Id, string Alias, DateTime JoinedAt);
