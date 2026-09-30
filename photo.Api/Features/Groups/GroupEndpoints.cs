using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Shared;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Taxonomy;
using photo.Infrastructure.Data;

namespace photo.Api.Features.Groups;

public static class GroupEndpoints
{
    public static IEndpointRouteBuilder MapGroupEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/admin/groups", Create)
            .RequireAuthorization(p => p.RequireRole("SiteAdmin"));
        app.MapPatch("/admin/groups/{id:guid}", Rename)
            .RequireAuthorization(p => p.RequireRole("SiteAdmin"));
        app.MapPost("/admin/groups/{id:guid}/taxonomy", LinkNode)
            .RequireAuthorization(p => p.RequireRole("SiteAdmin"));

        var groups = app.MapGroup("/groups");
        groups.MapPost("/", Start).RequireAuthorization();
        groups.MapGet("/", Browse);
        groups.MapGet("/{id:guid}", Get);
        groups.MapPost("/{id:guid}/memberships", Join).RequireAuthorization();
        groups.MapDelete("/{id:guid}/memberships/me", Leave).RequireAuthorization();
        groups.MapGet("/{id:guid}/members", Members).RequireAuthorization();

        app.MapGet("/members/me/groups", MyGroups).RequireAuthorization();

        return app;
    }

    private static async Task<IResult> Create(
        CreateGroupRequest request,
        HttpContext context,
        PhotoDbContext db,
        CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var now = new UtcTimestamp(DateTime.UtcNow);
        var (group, error) = await AddGroupAsync(db, memberId, request.Name, request.TaxonomyNodeIds, request.MemberThreshold, now, ct);
        if (group is null) return error!;
        await db.SaveChangesAsync(ct);

        var response = (await ProjectAsync(db, db.Groups.Where(g => g.Id == group.Id), memberId, ct)).Single();
        return Results.Created($"/groups/{group.Id.Id}", response);
    }

    /// <summary>
    /// A Paid Tier Member starts a Group (ADR-0011): they join it and become its Group Admin (ADR-0010).
    /// It gets the default member threshold, so one that never takes off goes Dormant like any other.
    /// </summary>
    private static async Task<IResult> Start(StartGroupRequest request, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();
        var founder = await db.Users.FirstOrDefaultAsync(u => u.Id == memberId, ct);
        if (founder is not { IsPaidTier: true })
            return Results.Json(new { message = "Starting a Group is a Paid Tier feature." }, statusCode: StatusCodes.Status403Forbidden);

        var now = new UtcTimestamp(DateTime.UtcNow);
        var (group, error) = await AddGroupAsync(db, memberId, request.Name, request.TaxonomyNodeIds, null, now, ct);
        if (group is null) return error!;
        db.GroupMemberships.Add(GroupMembership.Join(group, memberId, now));
        db.GroupAdmins.Add(GroupAdmin.Appoint(group, founder, now));
        await db.SaveChangesAsync(ct);

        var response = (await ProjectAsync(db, db.Groups.Where(g => g.Id == group.Id), memberId, ct)).Single();
        return Results.Created($"/groups/{group.Id.Id}", response with { CanModerate = true });
    }

    /// <summary>Validates a new Group and adds it, with its taxonomy links, to the context (not yet saved).</summary>
    private static async Task<(ActiveGroup? Group, IResult? Error)> AddGroupAsync(
        PhotoDbContext db, MemberId createdBy, string name, IReadOnlyList<Guid>? taxonomyNodeIds, int? memberThreshold,
        UtcTimestamp now, CancellationToken ct)
    {
        GroupName groupName;
        MemberThreshold? threshold;
        try
        {
            groupName = new GroupName(name);
            threshold = memberThreshold is { } t ? new MemberThreshold(t) : null;
        }
        catch (ArgumentException ex) { return (null, Results.BadRequest(ex.Message)); }

        var nodeIds = (taxonomyNodeIds ?? []).Distinct().Select(id => new TaxonomyNodeId(id)).ToList();
        if (nodeIds.Count == 0) return (null, Results.BadRequest("A Group must link to at least one taxonomy node."));

        var found = await db.TaxonomyNodes.CountAsync(n => nodeIds.Contains(n.Id), ct);
        if (found != nodeIds.Count) return (null, Results.BadRequest("Unknown taxonomy node."));

        var group = ActiveGroup.Create(groupName, createdBy, now, threshold);
        db.Groups.Add(group);
        foreach (var nodeId in nodeIds)
            db.GroupTaxonomies.Add(GroupTaxonomy.Create(group.Id, nodeId, createdBy, now));
        return (group, null);
    }

    private static async Task<IResult> Rename(Guid id, RenameGroupRequest request, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        GroupName name;
        try { name = new GroupName(request.Name); }
        catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }

        var groupId = new GroupId(id);
        var group = await db.Groups.FirstOrDefaultAsync(g => g.Id == groupId, ct);
        switch (group)
        {
            case null: return Results.NotFound();
            case ActiveGroup active: active.Rename(name); break;
            case DormantGroup dormant: dormant.Rename(name); break;
            default: return Results.Conflict("An Archived Group is read-only.");
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok((await ProjectAsync(db, db.Groups.Where(g => g.Id == groupId), context.GetMemberId(), ct)).Single());
    }

    /// <summary>
    /// Links one more taxonomy node, so the Group's Posts also roll up through it. Links are never removed
    /// (data-model.md): unlinking would pull past Posts out of that node's feed.
    /// </summary>
    private static async Task<IResult> LinkNode(Guid id, LinkTaxonomyNodeRequest request, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var groupId = new GroupId(id);
        var group = await db.Groups.FirstOrDefaultAsync(g => g.Id == groupId, ct);
        if (group is null) return Results.NotFound();
        if (group is ArchivedGroup) return Results.Conflict("An Archived Group is read-only.");

        var nodeId = new TaxonomyNodeId(request.TaxonomyNodeId);
        if (!await db.TaxonomyNodes.AnyAsync(n => n.Id == nodeId, ct)) return Results.BadRequest("Unknown taxonomy node.");
        if (await db.GroupTaxonomies.AnyAsync(l => l.GroupId == groupId && l.TaxonomyNodeId == nodeId, ct))
            return Results.Conflict("The Group is already linked to that node.");

        db.GroupTaxonomies.Add(GroupTaxonomy.Create(groupId, nodeId, memberId, new UtcTimestamp(DateTime.UtcNow)));
        await db.SaveChangesAsync(ct);
        return Results.Ok((await ProjectAsync(db, db.Groups.Where(g => g.Id == groupId), memberId, ct)).Single());
    }

    /// <summary>Active Groups only by default; optionally those linked to one taxonomy node.</summary>
    private static async Task<IResult> Browse(
        Guid? taxonomyNodeId,
        bool? includeInactive,
        HttpContext context,
        PhotoDbContext db,
        CancellationToken ct)
    {
        IQueryable<Group> query = db.Groups;
        if (includeInactive != true) query = query.Where(g => g is ActiveGroup);
        if (taxonomyNodeId is { } nodeGuid)
        {
            var nodeId = new TaxonomyNodeId(nodeGuid);
            query = query.Where(g => g.TaxonomyLinks.Any(l => l.TaxonomyNodeId == nodeId));
        }

        return Results.Ok(await ProjectAsync(db, query, context.GetMemberId(), ct));
    }

    private static async Task<IResult> Get(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var groupId = new GroupId(id);
        var result = await ProjectAsync(db, db.Groups.Where(g => g.Id == groupId), context.GetMemberId(), ct);
        if (result.Count == 0) return Results.NotFound();
        return Results.Ok(result[0] with { CanModerate = await GroupAdminEndpoints.CanModerateAsync(context, db, groupId, ct) });
    }

    private static async Task<IResult> Join(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var groupId = new GroupId(id);
        var group = await db.Groups.FirstOrDefaultAsync(g => g.Id == groupId, ct);
        if (group is null) return Results.NotFound();

        if (await db.GroupMemberships.AnyAsync(m => m.GroupId == groupId && m.MemberId == memberId, ct))
            return Results.NoContent();

        try { db.GroupMemberships.Add(GroupMembership.Join(group, memberId, new UtcTimestamp(DateTime.UtcNow))); }
        catch (InvalidOperationException ex) { return Results.Conflict(ex.Message); }

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> Leave(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var groupId = new GroupId(id);
        var affected = await db.GroupMemberships
            .Where(m => m.GroupId == groupId && m.MemberId == memberId)
            .ExecuteDeleteAsync(ct);

        return affected == 0 ? Results.NotFound() : Results.NoContent();
    }

    private static async Task<IResult> Members(Guid id, PhotoDbContext db, CancellationToken ct)
    {
        var groupId = new GroupId(id);
        if (!await db.Groups.AnyAsync(g => g.Id == groupId, ct)) return Results.NotFound();

        var members = await db.GroupMemberships
            .Where(m => m.GroupId == groupId)
            .Join(db.Users, m => m.MemberId, u => u.Id, (m, u) => new { u.Id, u.DisplayName, m.JoinedAt })
            .OrderBy(x => x.JoinedAt)
            .ToListAsync(ct);

        return Results.Ok(members.Select(m => new GroupMemberResponse(m.Id.Id, m.DisplayName.Value, m.JoinedAt.Value)).ToList());
    }

    private static async Task<IResult> MyGroups(HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var joined = db.GroupMemberships.Where(m => m.MemberId == memberId).Select(m => m.GroupId);
        return Results.Ok(await ProjectAsync(db, db.Groups.Where(g => joined.Contains(g.Id)), memberId, ct));
    }

    private static async Task<List<GroupResponse>> ProjectAsync(
        PhotoDbContext db, IQueryable<Group> query, MemberId? caller, CancellationToken ct)
    {
        var rows = await query
            .OrderBy(g => g.Name)
            .Select(g => new
            {
                Group = g,
                MemberCount = db.GroupMemberships.Count(m => m.GroupId == g.Id),
                IsMember = caller != null && db.GroupMemberships.Any(m => m.GroupId == g.Id && m.MemberId == caller),
                Nodes = g.TaxonomyLinks.Select(l => new { l.TaxonomyNodeId, l.TaxonomyNode.Name }).ToList(),
            })
            .ToListAsync(ct);

        return rows.Select(r => new GroupResponse(
                r.Group.Id.Id,
                r.Group.Name.Value,
                StatusOf(r.Group),
                r.MemberCount,
                string.Join(" · ", r.Nodes.Select(n => n.Name)),
                r.Nodes.Select(n => n.TaxonomyNodeId.Id).ToList(),
                r.IsMember))
            .ToList();
    }

    internal static string StatusOf(Group group) => group switch
    {
        ArchivedGroup => "Archived",
        DormantGroup => "Dormant",
        _ => "Active",
    };
}
