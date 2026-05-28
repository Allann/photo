using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Taxonomy;
using Xunit;

namespace photo.Tests.Features.Taxonomy;

public class PendingReparentProposalTests
{
    private static readonly TaxonomyNodeId NodeId = new(Guid.NewGuid());
    private static readonly TaxonomyNodeId CurrentParentId = new(Guid.NewGuid());
    private static readonly TaxonomyNodeId ProposedParentId = new(Guid.NewGuid());
    private static readonly MemberId Proposer = new(Guid.NewGuid());
    private static readonly MemberId Reviewer = new(Guid.NewGuid());
    private static readonly UtcTimestamp ProposedAt = new(DateTime.UtcNow);
    private static readonly UtcTimestamp ReviewedAt = new(DateTime.UtcNow.AddHours(1));

    [Fact]
    public void Create_ReturnsPendingReparentProposal()
    {
        var proposal = PendingReparentProposal.Create(NodeId, CurrentParentId, ProposedParentId, null, Proposer, ProposedAt);

        Assert.IsType<PendingReparentProposal>(proposal);
    }

    [Fact]
    public void Create_NullCurrentParentId_IsValid()
    {
        var proposal = PendingReparentProposal.Create(NodeId, null, ProposedParentId, null, Proposer, ProposedAt);

        Assert.Null(proposal.CurrentParentId);
    }

    [Fact]
    public void Approve_ReturnsApprovedReparentProposal()
    {
        var proposal = PendingReparentProposal.Create(NodeId, CurrentParentId, ProposedParentId, null, Proposer, ProposedAt);

        var approved = proposal.Approve(Reviewer, ReviewedAt);

        Assert.IsType<ApprovedReparentProposal>(approved);
    }

    [Fact]
    public void Approve_RecordsReviewerAndTimestamp()
    {
        var proposal = PendingReparentProposal.Create(NodeId, CurrentParentId, ProposedParentId, null, Proposer, ProposedAt);

        var approved = proposal.Approve(Reviewer, ReviewedAt, "Approved after review");

        Assert.Equal(Reviewer, approved.ReviewedBy);
        Assert.Equal(ReviewedAt.Value, approved.ReviewedAt.Value);
        Assert.Equal("Approved after review", approved.ReviewNotes);
    }

    [Fact]
    public void Reject_ReturnsRejectedReparentProposal()
    {
        var proposal = PendingReparentProposal.Create(NodeId, CurrentParentId, ProposedParentId, null, Proposer, ProposedAt);

        var rejected = proposal.Reject(Reviewer, ReviewedAt);

        Assert.IsType<RejectedReparentProposal>(rejected);
    }

    [Fact]
    public void Reject_RecordsReviewerAndTimestamp()
    {
        var proposal = PendingReparentProposal.Create(NodeId, CurrentParentId, ProposedParentId, null, Proposer, ProposedAt);

        var rejected = proposal.Reject(Reviewer, ReviewedAt, "Outside approved boundaries");

        Assert.Equal(Reviewer, rejected.ReviewedBy);
        Assert.Equal(ReviewedAt.Value, rejected.ReviewedAt.Value);
        Assert.Equal("Outside approved boundaries", rejected.ReviewNotes);
    }

    [Fact]
    public void ApprovedProposal_IsTerminal()
    {
        var approved = PendingReparentProposal.Create(NodeId, CurrentParentId, ProposedParentId, null, Proposer, ProposedAt)
                                              .Approve(Reviewer, ReviewedAt);

        var methods = typeof(ApprovedReparentProposal).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                                                      .Select(m => m.Name);

        Assert.DoesNotContain("Approve", methods);
        Assert.DoesNotContain("Reject", methods);
    }
}
