namespace photo.Api.Features.Groups;

public sealed record CreateGroupRequest(string Name, IReadOnlyList<Guid> TaxonomyNodeIds, int? MemberThreshold);

public sealed record GroupResponse(
    Guid Id,
    string Name,
    string Status,
    int MemberCount,
    string TaxonomyPath,
    IReadOnlyList<Guid> TaxonomyNodeIds,
    bool IsMember);

public sealed record GroupMemberResponse(Guid Id, string Alias, DateTime JoinedAt);
