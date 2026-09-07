namespace photo.Api.Features.Taxonomy;

public record SubmitReparentProposalRequest(Guid ProposedParentId, string? Reason);
