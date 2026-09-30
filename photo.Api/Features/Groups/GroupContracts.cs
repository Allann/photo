namespace photo.Api.Features.Groups;

public sealed record CreateGroupRequest(string Name, IReadOnlyList<Guid> TaxonomyNodeIds, int? MemberThreshold);

/// <summary>A Paid Tier Member starting their own Group; the threshold is the default.</summary>
public sealed record StartGroupRequest(string Name, IReadOnlyList<Guid> TaxonomyNodeIds);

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
