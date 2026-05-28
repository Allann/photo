using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Taxonomy;

public abstract class ReparentProposal
{
    public ProposalId Id { get; private set; } = null!;
    public TaxonomyNodeId NodeId { get; private set; } = null!;
    public TaxonomyNodeId? CurrentParentId { get; private set; }
    public TaxonomyNodeId ProposedParentId { get; private set; } = null!;
    public string? Reason { get; private set; }
    public MemberId ProposedBy { get; private set; } = null!;
    public UtcTimestamp ProposedAt { get; private set; } = null!;

    protected ReparentProposal() { }

    protected ReparentProposal(
        ProposalId id,
        TaxonomyNodeId nodeId,
        TaxonomyNodeId? currentParentId,
        TaxonomyNodeId proposedParentId,
        string? reason,
        MemberId proposedBy,
        UtcTimestamp proposedAt)
    {
        Id = id;
        NodeId = nodeId;
        CurrentParentId = currentParentId;
        ProposedParentId = proposedParentId;
        Reason = reason;
        ProposedBy = proposedBy;
        ProposedAt = proposedAt;
    }
}
