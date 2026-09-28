using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Posts;
using photo.Api.Features.Shared;
using photo.Domain.Features.Critiques;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Shared;
using photo.Infrastructure.Data;
using CritiqueEntity = photo.Domain.Features.Critiques.Critique;

namespace photo.Api.Features.Critique;

/// <summary>Structured Critique on Posts that carry a Critique Request.</summary>
public static class CritiqueEndpoints
{
    public static IEndpointRouteBuilder MapCritiqueEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/critique-criteria", ListCriteria);
        app.MapPost("/posts/{id:guid}/critiques", Submit).RequireAuthorization();
        app.MapGet("/posts/{id:guid}/critiques", List);
        app.MapGet("/posts/{id:guid}/critiques/aggregate", Aggregate);
        app.MapDelete("/admin/groups/{groupId:guid}/posts/{postId:guid}/critiques/{critiqueId:guid}", Remove)
            .RequireAuthorization(p => p.RequireRole("GroupAdmin", "SiteAdmin"));

        return app;
    }

    /// <summary>The criteria a new Critique must score, in display order.</summary>
    private static async Task<IResult> ListCriteria(PhotoDbContext db, CancellationToken ct) =>
        Results.Ok((await db.CritiqueCriteria.OrderBy(c => c.SortOrder).ThenBy(c => c.Code).ToListAsync(ct))
            .Select(c => new CriterionResponse(c.Code, c.Label, c.Type.Code, c.SortOrder)));

    private static async Task<IResult> Submit(
        Guid id,
        SubmitCritiqueRequest request,
        HttpContext context,
        PhotoDbContext db,
        CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var pid = new PostId(id);
        var (post, gate) = await PostEndpoints.OpenAsync(db, pid, await PostViewer.FromAsync(context, db, ct), ct);
        if (gate is not null) return gate;
        if (await db.Critiques.AnyAsync(c => c.PostId == pid && c.CriticId == memberId, ct))
            return Results.Conflict("You have already Critiqued this Post.");

        var group = await db.Groups.SingleAsync(g => g.Id == post!.GroupId, ct);
        var criteria = await db.CritiqueCriteria.ToListAsync(ct);

        CritiqueEntity critique;
        try
        {
            var scores = (request.Scores ?? []).Select(s => new CriterionScore(s.Criterion, new CritiqueScore(s.Score))).ToList();
            critique = CritiqueEntity.Submit(
                post!, group, memberId, criteria, scores, CritiqueText.FromOptional(request.Text), new UtcTimestamp(DateTime.UtcNow));
        }
        catch (CritiqueRejectedException ex) { return Results.UnprocessableEntity(ex.Message); }
        catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }

        db.Critiques.Add(critique);
        await db.SaveChangesAsync(ct);

        var response = (await ResponsesAsync(db, [critique], ct)).Single();
        return Results.Created($"/posts/{id}/critiques/{critique.Id.Id}", response);
    }

    /// <summary>Oldest first, so the discussion reads in order.</summary>
    private static async Task<IResult> List(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var pid = new PostId(id);
        var (_, gate) = await PostEndpoints.OpenAsync(db, pid, await PostViewer.FromAsync(context, db, ct), ct);
        if (gate is not null) return gate;

        var critiques = await db.Critiques.Where(c => c.PostId == pid).OrderBy(c => c.SubmittedAt).ToListAsync(ct);
        return Results.Ok(await ResponsesAsync(db, critiques, ct));
    }

    private static async Task<IResult> Aggregate(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var pid = new PostId(id);
        var (_, gate) = await PostEndpoints.OpenAsync(db, pid, await PostViewer.FromAsync(context, db, ct), ct);
        if (gate is not null) return gate;

        var critiques = await db.Critiques.Where(c => c.PostId == pid).ToListAsync(ct);
        var criteria = await db.CritiqueCriteria.ToDictionaryAsync(c => c.Code, ct);

        return Results.Ok(new CritiqueAggregateResponse(id, critiques.Count, MeanPerCriterion(critiques, criteria)));
    }

    /// <summary>The mean score (2 dp) per criterion across the given Critiques, in criterion display order.</summary>
    internal static List<CriterionAggregateResponse> MeanPerCriterion(
        IEnumerable<CritiqueEntity> critiques, IReadOnlyDictionary<string, CritiqueCriterion> criteria) =>
        critiques
            .SelectMany(c => c.Scores)
            .GroupBy(s => s.CriterionCode)
            .Select(g => (Criterion: criteria[g.Key], Mean: g.Average(s => s.Score.Value), Count: g.Count()))
            .OrderBy(a => a.Criterion.SortOrder)
            .ThenBy(a => a.Criterion.Code)
            .Select(a => new CriterionAggregateResponse(
                a.Criterion.Code, a.Criterion.Label, a.Criterion.Type.Code, Math.Round(a.Mean, 2), a.Count))
            .ToList();

    /// <summary>
    /// A Group Admin removes an abusive Critique from a Post in their Group, with the same
    /// "their Group" rule as removing a Post; a Site Admin may remove from any Group.
    /// </summary>
    private static async Task<IResult> Remove(
        Guid groupId, Guid postId, Guid critiqueId, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var gid = new GroupId(groupId);
        if (!context.User.IsInRole("SiteAdmin")
            && !await db.GroupMemberships.AnyAsync(m => m.GroupId == gid && m.MemberId == memberId, ct))
            return Results.Forbid();

        var pid = new PostId(postId);
        if (!await db.Posts.AnyAsync(p => p.Id == pid && p.GroupId == gid, ct)) return Results.NotFound();

        var cid = new CritiqueId(critiqueId);
        var critique = await db.Critiques.FirstOrDefaultAsync(c => c.Id == cid && c.PostId == pid, ct);
        if (critique is null) return Results.NotFound();

        db.Critiques.Remove(critique);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<List<CritiqueResponse>> ResponsesAsync(
        PhotoDbContext db, IReadOnlyList<CritiqueEntity> critiques, CancellationToken ct)
    {
        var criticIds = critiques.Select(c => c.CriticId).Distinct().ToList();
        var aliases = await db.Users.Where(u => criticIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName.Value, ct);
        var criteria = await db.CritiqueCriteria.ToDictionaryAsync(c => c.Code, ct);

        return critiques.Select(c => new CritiqueResponse(
                c.Id.Id,
                c.PostId.Id,
                c.CriticId.Id,
                aliases.GetValueOrDefault(c.CriticId, "Unknown member"),
                c.Text?.Value,
                c.Scores
                    .Select(s => (Criterion: criteria[s.CriterionCode], s.Score))
                    .OrderBy(x => x.Criterion.SortOrder)
                    .Select(x => new ScoreResponse(x.Criterion.Code, x.Criterion.Label, x.Criterion.Type.Code, x.Score.Value))
                    .ToList(),
                c.SubmittedAt.Value))
            .ToList();
    }
}
