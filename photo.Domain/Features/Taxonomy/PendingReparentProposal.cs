using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Taxonomy;

public class PendingReparentProposal : ReparentProposal
{
    private PendingReparentProposal() { }

    private PendingReparentProposal(
        ProposalId id,
        TaxonomyNodeId nodeId,
        TaxonomyNodeId? currentParentId,
        TaxonomyNodeId proposedParentId,
        string? reason,
        MemberId proposedBy,
        UtcTimestamp proposedAt)
        : base(id, nodeId, currentParentId, proposedParentId, reason, proposedBy, proposedAt) { }

    public static PendingReparentProposal Create(
        TaxonomyNodeId nodeId,
        TaxonomyNodeId? currentParentId,
        TaxonomyNodeId proposedParentId,
        string? reason,
        MemberId proposedBy,
        UtcTimestamp proposedAt) =>
        new PendingReparentProposal(new ProposalId(Guid.NewGuid()), nodeId, currentParentId, proposedParentId, reason, proposedBy, proposedAt);

    public ApprovedReparentProposal Approve(MemberId reviewedBy, UtcTimestamp reviewedAt, string? notes = null) =>
        new ApprovedReparentProposal(Id, NodeId, CurrentParentId, ProposedParentId, Reason, ProposedBy, ProposedAt, reviewedBy, reviewedAt, notes);

    public RejectedReparentProposal Reject(MemberId reviewedBy, UtcTimestamp reviewedAt, string? notes = null) =>
        new RejectedReparentProposal(Id, NodeId, CurrentParentId, ProposedParentId, Reason, ProposedBy, ProposedAt, reviewedBy, reviewedAt, notes);
}
