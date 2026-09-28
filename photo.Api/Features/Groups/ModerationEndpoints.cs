using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Posts;
using photo.Api.Features.Shared;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Moderation;
using photo.Domain.Features.Posts;
using photo.Domain.Features.Shared;
using photo.Infrastructure.Data;

namespace photo.Api.Features.Groups;

public sealed record ReportRequest(string Reason);

public sealed record ResolveReportRequest(string? Note);

/// <summary>A Report as moderators see it. <see cref="CritiqueId"/> is set for a report on a Critique.</summary>
public sealed record ReportResponse(
    Guid Id,
    Guid GroupId,
    string Target,
    Guid PostId,
    Guid? CritiqueId,
    Guid ReporterId,
    string ReporterAlias,
    string Reason,
    DateTime ReportedAt,
    bool Open,
    DateTime? ResolvedAt,
    string? ResolutionNote);

/// <summary>
/// Group moderation: pinning Posts, removing Members, and Reports. Group Admin powers are strictly scoped to the
/// Group they were appointed to; the Site Admin may act in any Group (<see cref="GroupAdminEndpoints.CanModerateAsync"/>).
/// </summary>
public static class ModerationEndpoints
{
    public static IEndpointRouteBuilder MapModerationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/groups/{id:guid}/posts/{postId:guid}/pin", Pin).RequireAuthorization();
        app.MapDelete("/groups/{id:guid}/posts/{postId:guid}/pin", Unpin).RequireAuthorization();
        app.MapDelete("/groups/{id:guid}/members/{memberId:guid}", RemoveMember).RequireAuthorization();

        app.MapPost("/posts/{id:guid}/reports", ReportPost).RequireAuthorization();
        app.MapPost("/critiques/{id:guid}/reports", ReportCritique).RequireAuthorization();
        app.MapGet("/admin/groups/{id:guid}/reports", GroupReports).RequireAuthorization();
        app.MapGet("/admin/reports", AllReports).RequireAuthorization(p => p.RequireRole("SiteAdmin"));
        app.MapPost("/admin/reports/{id:guid}/resolve", Resolve).RequireAuthorization();

        return app;
    }

    private static Task<IResult> Pin(Guid id, Guid postId, HttpContext context, PhotoDbContext db, CancellationToken ct) =>
        ChangePostAsync(id, postId, context, db, post => post.Pin(new UtcTimestamp(DateTime.UtcNow)), ct);

    private static Task<IResult> Unpin(Guid id, Guid postId, HttpContext context, PhotoDbContext db, CancellationToken ct) =>
        ChangePostAsync(id, postId, context, db, post => post.Unpin(), ct);

    private static async Task<IResult> ChangePostAsync(
        Guid groupId, Guid postId, HttpContext context, PhotoDbContext db, Action<Post> change, CancellationToken ct)
    {
        var gid = new GroupId(groupId);
        if (!await GroupAdminEndpoints.CanModerateAsync(context, db, gid, ct)) return Results.Forbid();

        var pid = new PostId(postId);
        var post = await db.Posts.FirstOrDefaultAsync(p => p.Id == pid && p.GroupId == gid, ct);
        if (post is null) return Results.NotFound();

        change(post);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Removes a Member from the Group. Their Posts stay; they can be removed separately.</summary>
    private static async Task<IResult> RemoveMember(Guid id, Guid memberId, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var gid = new GroupId(id);
        if (!await GroupAdminEndpoints.CanModerateAsync(context, db, gid, ct)) return Results.Forbid();

        var mid = new MemberId(memberId);
        var affected = await db.GroupMemberships.Where(m => m.GroupId == gid && m.MemberId == mid).ExecuteDeleteAsync(ct);
        return affected == 0 ? Results.NotFound() : Results.NoContent();
    }

    private static async Task<IResult> ReportPost(Guid id, ReportRequest request, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var viewer = await PostViewer.FromAsync(context, db, ct);
        var (post, gate) = await PostEndpoints.OpenAsync(db, new PostId(id), viewer, ct);
        if (gate is not null) return gate;

        var pid = post!.Id;
        if (await db.Reports.OfType<PostReport>().AnyAsync(r => r.PostId == pid && r.ReporterId == viewer.MemberId && r.Resolution == null, ct))
            return Results.Conflict("You have already reported this Post.");

        PostReport report;
        try { report = PostReport.File(post, viewer.MemberId!, new ReportReason(request.Reason), new UtcTimestamp(DateTime.UtcNow)); }
        catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }

        db.Reports.Add(report);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/admin/reports/{report.Id.Id}", (await ResponsesAsync(db, [report], ct)).Single());
    }

    private static async Task<IResult> ReportCritique(Guid id, ReportRequest request, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var cid = new CritiqueId(id);
        var critique = await db.Critiques.FirstOrDefaultAsync(c => c.Id == cid, ct);
        if (critique is null) return Results.NotFound();

        var viewer = await PostViewer.FromAsync(context, db, ct);
        var (post, gate) = await PostEndpoints.OpenAsync(db, critique.PostId, viewer, ct);
        if (gate is not null) return gate;

        if (await db.Reports.OfType<CritiqueReport>().AnyAsync(r => r.CritiqueId == cid && r.ReporterId == viewer.MemberId && r.Resolution == null, ct))
            return Results.Conflict("You have already reported this Critique.");

        CritiqueReport report;
        try { report = CritiqueReport.File(critique, post!, viewer.MemberId!, new ReportReason(request.Reason), new UtcTimestamp(DateTime.UtcNow)); }
        catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }

        db.Reports.Add(report);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/admin/reports/{report.Id.Id}", (await ResponsesAsync(db, [report], ct)).Single());
    }

    /// <summary>The Group's Reports for its Group Admins (and the Site Admin): open ones, or all with <c>?includeResolved=true</c>.</summary>
    private static async Task<IResult> GroupReports(Guid id, bool? includeResolved, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var gid = new GroupId(id);
        if (!await GroupAdminEndpoints.CanModerateAsync(context, db, gid, ct)) return Results.Forbid();
        return Results.Ok(await ListAsync(db, db.Reports.Where(r => r.GroupId == gid), includeResolved == true, ct));
    }

    /// <summary>Every Group's Reports, for the Site Admin.</summary>
    private static async Task<IResult> AllReports(bool? includeResolved, PhotoDbContext db, CancellationToken ct) =>
        Results.Ok(await ListAsync(db, db.Reports, includeResolved == true, ct));

    private static async Task<IResult> Resolve(Guid id, ResolveReportRequest request, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var rid = new ReportId(id);
        var report = await db.Reports.FirstOrDefaultAsync(r => r.Id == rid, ct);
        if (report is null) return Results.NotFound();
        if (!await GroupAdminEndpoints.CanModerateAsync(context, db, report.GroupId, ct)) return Results.Forbid();
        if (!report.IsOpen) return Results.Conflict("This Report has already been resolved.");

        report.Resolve(context.GetMemberId()!, request.Note, new UtcTimestamp(DateTime.UtcNow));
        await db.SaveChangesAsync(ct);
        return Results.Ok((await ResponsesAsync(db, [report], ct)).Single());
    }

    private static async Task<List<ReportResponse>> ListAsync(PhotoDbContext db, IQueryable<Report> reports, bool includeResolved, CancellationToken ct)
    {
        if (!includeResolved) reports = reports.Where(r => r.Resolution == null);
        return await ResponsesAsync(db, await reports.OrderBy(r => r.ReportedAt).ToListAsync(ct), ct);
    }

    private static async Task<List<ReportResponse>> ResponsesAsync(PhotoDbContext db, IReadOnlyList<Report> reports, CancellationToken ct)
    {
        var reporterIds = reports.Select(r => r.ReporterId).Distinct().ToList();
        var aliases = await db.Users.Where(u => reporterIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName.Value, ct);

        return reports.Select(r =>
        {
            var (target, postId, critiqueId) = r switch
            {
                PostReport p => ("post", p.PostId.Id, (Guid?)null),
                CritiqueReport c => ("critique", c.PostId.Id, c.CritiqueId.Id),
                _ => throw new InvalidOperationException($"Unknown report type {r.GetType().Name}."),
            };
            return new ReportResponse(
                r.Id.Id, r.GroupId.Id, target, postId, critiqueId, r.ReporterId.Id,
                aliases.GetValueOrDefault(r.ReporterId, "Unknown member"), r.Reason.Value, r.ReportedAt.Value,
                r.IsOpen, r.Resolution?.ResolvedAt.Value, r.Resolution?.Note);
        }).ToList();
    }
}
