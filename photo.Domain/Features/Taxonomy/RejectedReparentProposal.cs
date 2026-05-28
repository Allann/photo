using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.Taxonomy;

public class RejectedReparentProposal : ReparentProposal
{
    public MemberId ReviewedBy { get; private set; } = null!;
    public UtcTimestamp ReviewedAt { get; private set; } = null!;
    public string? ReviewNotes { get; private set; }

    private RejectedReparentProposal() { }

    internal RejectedReparentProposal(
        ProposalId id,
        TaxonomyNodeId nodeId,
        TaxonomyNodeId? currentParentId,
        TaxonomyNodeId proposedParentId,
        string? reason,
        MemberId proposedBy,
        UtcTimestamp proposedAt,
        MemberId reviewedBy,
        UtcTimestamp reviewedAt,
        string? reviewNotes)
        : base(id, nodeId, currentParentId, proposedParentId, reason, proposedBy, proposedAt)
    {
        ReviewedBy = reviewedBy;
        ReviewedAt = reviewedAt;
        ReviewNotes = reviewNotes;
    }
}
