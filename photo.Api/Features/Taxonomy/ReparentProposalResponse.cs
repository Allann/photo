namespace photo.Api.Features.Taxonomy;

public record ReparentProposalResponse(
    Guid Id,
    Guid NodeId,
    Guid? CurrentParentId,
    Guid ProposedParentId,
    string? Reason,
    Guid ProposedBy,
    DateTime ProposedAt,
    string Status,
    Guid? ReviewedBy,
    DateTime? ReviewedAt,
    string? ReviewNotes);
