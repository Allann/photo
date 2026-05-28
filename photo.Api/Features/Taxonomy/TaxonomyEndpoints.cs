using Microsoft.EntityFrameworkCore;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Taxonomy;
using photo.Infrastructure.Data;

namespace photo.Api.Features.Taxonomy;

public static class TaxonomyEndpoints
{
    public static IEndpointRouteBuilder MapTaxonomyEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/admin/taxonomy/nodes", CreateNode)
            .RequireAuthorization(p => p.RequireRole("SiteAdmin"));

        var publicGroup = app.MapGroup("/taxonomy");
        publicGroup.MapGet("/", GetAll);
        publicGroup.MapGet("/{slug}", GetBySlug);

        return app;
    }

    private static async Task<IResult> CreateNode(
        CreateTaxonomyNodeRequest request,
        HttpContext context,
        PhotoDbContext db,
        CancellationToken ct)
    {
        var memberId = GetMemberIdFromClaims(context);
        if (memberId is null) return Results.Unauthorized();

        Slug slug;
        try { slug = new Slug(request.Slug); }
        catch (ArgumentException) { return Results.BadRequest("Invalid slug."); }

        var slugExists = await db.TaxonomyNodes.AnyAsync(n => n.Slug == slug, ct);
        if (slugExists) return Results.Conflict("Slug is already taken.");

        TaxonomyPath path;
        TaxonomyNodeId? parentId = null;

        if (request.ParentId is { } pid)
        {
            var parent = await db.TaxonomyNodes.FirstOrDefaultAsync(
                n => n.Id == new TaxonomyNodeId(pid), ct);
            if (parent is null) return Results.NotFound("Parent node not found.");
            parentId = parent.Id;
            try { path = new TaxonomyPath($"{parent.Path.Value}/{slug.Value}"); }
            catch (ArgumentException) { return Results.BadRequest("Invalid path."); }
        }
        else
        {
            try { path = new TaxonomyPath($"/{slug.Value}"); }
            catch (ArgumentException) { return Results.BadRequest("Invalid path."); }
        }

        var now = new UtcTimestamp(DateTime.UtcNow);
        var node = parentId is null
            ? TaxonomyNode.CreateRoot(request.Name, slug, path, memberId, now)
            : TaxonomyNode.CreateChild(request.Name, slug, path, parentId, memberId, now);

        db.TaxonomyNodes.Add(node);
        await db.SaveChangesAsync(ct);

        return Results.Created($"/taxonomy/{slug.Value}", ToResponse(node));
    }

    private static async Task<IResult> GetAll(PhotoDbContext db, CancellationToken ct)
    {
        var allNodes = await db.TaxonomyNodes
            .OrderBy(n => n.SortOrder)
            .ThenBy(n => n.Name)
            .ToListAsync(ct);

        var roots = allNodes
            .Where(n => n.ParentId is null)
            .Select(n => BuildResponse(n, allNodes))
            .ToList();

        return Results.Ok(roots);
    }

    private static async Task<IResult> GetBySlug(
        string slug,
        PhotoDbContext db,
        CancellationToken ct)
    {
        Slug slugVo;
        try { slugVo = new Slug(slug); }
        catch (ArgumentException) { return Results.NotFound(); }

        var allNodes = await db.TaxonomyNodes
            .OrderBy(n => n.SortOrder)
            .ThenBy(n => n.Name)
            .ToListAsync(ct);

        var node = allNodes.FirstOrDefault(n => n.Slug == slugVo);
        if (node is null) return Results.NotFound();

        return Results.Ok(BuildResponse(node, allNodes));
    }

    private static TaxonomyNodeResponse BuildResponse(
        TaxonomyNode node,
        IReadOnlyList<TaxonomyNode> allNodes)
    {
        var children = allNodes
            .Where(n => n.ParentId == node.Id)
            .Select(n => BuildResponse(n, allNodes))
            .ToList();

        return ToResponse(node, children);
    }

    private static TaxonomyNodeResponse ToResponse(
        TaxonomyNode node,
        IReadOnlyList<TaxonomyNodeResponse>? children = null) =>
        new(node.Id.Id,
            node.Name,
            node.Slug.Value,
            node.Path.Value,
            node.ParentId?.Id,
            children ?? []);

    private static MemberId? GetMemberIdFromClaims(HttpContext context)
    {
        var sub = context.User.FindFirst("sub")?.Value
                  ?? context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (sub is null || !Guid.TryParse(sub, out var guid)) return null;
        return new MemberId(guid);
    }
}
