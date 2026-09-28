using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Shared;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Taxonomy;
using photo.Infrastructure.Data;

namespace photo.Api.Features.Taxonomy;

public static class ReparentProposalEndpoints
{
    public static IEndpointRouteBuilder MapReparentProposalEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/taxonomy/nodes/{id:guid}/reparent-proposals", SubmitProposal).RequireAuthorization();

        app.MapGet("/admin/taxonomy/reparent-proposals", ListPending)
            .RequireAuthorization(p => p.RequireRole("SiteAdmin"));

        app.MapPost("/admin/taxonomy/reparent-proposals/{id:guid}/approve", Approve)
            .RequireAuthorization(p => p.RequireRole("SiteAdmin"));

        app.MapPost("/admin/taxonomy/reparent-proposals/{id:guid}/reject", Reject)
            .RequireAuthorization(p => p.RequireRole("SiteAdmin"));

        return app;
    }

    private static async Task<IResult> Reject(
        Guid id,
        ReviewReparentProposalRequest request,
        HttpContext context,
        PhotoDbContext db,
        CancellationToken ct)
    {
        var reviewer = context.GetMemberId();
        if (reviewer is null) return Results.Unauthorized();

        var proposalId = new ProposalId(id);
        var proposal = await db.ReparentProposals.FirstOrDefaultAsync(p => p.Id == proposalId, ct);
        if (proposal is null) return Results.NotFound();
        if (proposal is not PendingReparentProposal pending)
            return Results.Conflict("Proposal has already been reviewed.");

        var rejected = pending.Reject(reviewer, new UtcTimestamp(DateTime.UtcNow), request.Notes);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        db.ReparentProposals.Remove(pending);
        await db.SaveChangesAsync(ct);
        db.ReparentProposals.Add(rejected);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return Results.Ok(ToResponse(rejected));
    }

    private static async Task<IResult> Approve(
        Guid id,
        ReviewReparentProposalRequest request,
        HttpContext context,
        PhotoDbContext db,
        CancellationToken ct)
    {
        var reviewer = context.GetMemberId();
        if (reviewer is null) return Results.Unauthorized();

        var proposalId = new ProposalId(id);
        var proposal = await db.ReparentProposals.FirstOrDefaultAsync(p => p.Id == proposalId, ct);
        if (proposal is null) return Results.NotFound();
        if (proposal is not PendingReparentProposal pending)
            return Results.Conflict("Proposal has already been reviewed.");

        var allNodes = await db.TaxonomyNodes.ToListAsync(ct);
        var node = allNodes.FirstOrDefault(n => n.Id == pending.NodeId);
        if (node is null) return Results.NotFound("Node not found.");

        var newParent = allNodes.FirstOrDefault(n => n.Id == pending.ProposedParentId);
        if (newParent is null) return Results.NotFound("Proposed parent not found.");
        // The tree may have changed since the proposal was made.
        if (IsSelfOrDescendant(newParent, node))
            return Results.Conflict("The proposed parent is now the node itself or one of its descendants.");

        var descendants = allNodes.Where(n => n.Path.Value.StartsWith(node.Path.Value + "/")).ToList();
        var newPath = new TaxonomyPath($"{newParent.Path.Value}/{node.Slug.Value}");
        node.Reparent(newParent.Id, newPath, descendants);

        var approved = pending.Approve(reviewer, new UtcTimestamp(DateTime.UtcNow), request.Notes);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        db.ReparentProposals.Remove(pending);
        await db.SaveChangesAsync(ct);
        db.ReparentProposals.Add(approved);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return Results.Ok(ToResponse(approved));
    }

    private static async Task<IResult> ListPending(PhotoDbContext db, CancellationToken ct)
    {
        var pending = await db.ReparentProposals
            .OfType<PendingReparentProposal>()
            .ToListAsync(ct);

        return Results.Ok(pending.Select(ToResponse));
    }

    private static async Task<IResult> SubmitProposal(
        Guid id,
        SubmitReparentProposalRequest request,
        HttpContext context,
        PhotoDbContext db,
        CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var nodeId = new TaxonomyNodeId(id);
        var node = await db.TaxonomyNodes.FirstOrDefaultAsync(n => n.Id == nodeId, ct);
        if (node is null) return Results.NotFound("Node not found.");

        if (!await IsGroupAdminForNodeAsync(db, memberId, nodeId, ct))
            return Results.Forbid();

        var proposedParentId = new TaxonomyNodeId(request.ProposedParentId);
        var proposedParent = await db.TaxonomyNodes.FirstOrDefaultAsync(n => n.Id == proposedParentId, ct);
        if (proposedParent is null) return Results.NotFound("Proposed parent node not found.");
        if (proposedParentId == node.ParentId) return Results.BadRequest("That is already the node's parent.");
        if (IsSelfOrDescendant(proposedParent, node))
            return Results.BadRequest("A node cannot be moved under itself or one of its descendants.");

        var proposal = PendingReparentProposal.Create(
            node.Id, node.ParentId, proposedParentId, request.Reason, memberId, new UtcTimestamp(DateTime.UtcNow));

        db.ReparentProposals.Add(proposal);
        await db.SaveChangesAsync(ct);

        return Results.Created($"/admin/taxonomy/reparent-proposals/{proposal.Id.Id}", ToResponse(proposal));
    }

    private static bool IsSelfOrDescendant(TaxonomyNode candidate, TaxonomyNode node) =>
        candidate.Id == node.Id || candidate.Path.Value.StartsWith(node.Path.Value + "/", StringComparison.Ordinal);

    /// <summary>
    /// Only an appointed Group Admin (holding the Paid Tier) of a Group linked to the node may propose moving it.
    /// </summary>
    private static async Task<bool> IsGroupAdminForNodeAsync(PhotoDbContext db, MemberId memberId, TaxonomyNodeId nodeId, CancellationToken ct)
    {
        var member = await db.Users.FirstOrDefaultAsync(u => u.Id == memberId, ct);
        if (member is not { IsPaidTier: true }) return false;

        return await db.GroupAdmins.AnyAsync(a => a.MemberId == memberId
            && db.GroupTaxonomies.Any(gt => gt.GroupId == a.GroupId && gt.TaxonomyNodeId == nodeId), ct);
    }

    private static ReparentProposalResponse ToResponse(ReparentProposal proposal) => proposal switch
    {
        ApprovedReparentProposal approved => new ReparentProposalResponse(
            approved.Id.Id, approved.NodeId.Id, approved.CurrentParentId?.Id, approved.ProposedParentId.Id,
            approved.Reason, approved.ProposedBy.Id, approved.ProposedAt.Value, "Approved",
            approved.ReviewedBy.Id, approved.ReviewedAt.Value, approved.ReviewNotes),
        RejectedReparentProposal rejected => new ReparentProposalResponse(
            rejected.Id.Id, rejected.NodeId.Id, rejected.CurrentParentId?.Id, rejected.ProposedParentId.Id,
            rejected.Reason, rejected.ProposedBy.Id, rejected.ProposedAt.Value, "Rejected",
            rejected.ReviewedBy.Id, rejected.ReviewedAt.Value, rejected.ReviewNotes),
        _ => new ReparentProposalResponse(
            proposal.Id.Id, proposal.NodeId.Id, proposal.CurrentParentId?.Id, proposal.ProposedParentId.Id,
            proposal.Reason, proposal.ProposedBy.Id, proposal.ProposedAt.Value, "Pending",
            null, null, null),
    };

}
