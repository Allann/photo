using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Groups;
using photo.Api.Features.Shared;
using photo.Api.Features.Works;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Posts;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Works;
using photo.Infrastructure.Data;

namespace photo.Api.Features.Posts;

public static class PostEndpoints
{
    public static IEndpointRouteBuilder MapPostEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/groups/{groupId:guid}/posts", Create).RequireAuthorization();
        app.MapGet("/groups/{groupId:guid}/posts", ListForGroup);
        app.MapGet("/posts/feed", Feed).RequireAuthorization();
        app.MapGet("/taxonomy/{slug}/feed", TaxonomyFeed);
        app.MapGet("/posts/{id:guid}", Get);
        app.MapGet("/posts/{id:guid}/follow-ups", FollowUps);
        app.MapDelete("/posts/{id:guid}", Delete).RequireAuthorization();
        app.MapPost("/posts/{id:guid}/appreciation", Appreciate).RequireAuthorization();
        app.MapDelete("/posts/{id:guid}/appreciation", Unappreciate).RequireAuthorization();
        app.MapDelete("/admin/groups/{groupId:guid}/posts/{postId:guid}", Remove).RequireAuthorization();

        return app;
    }

    private static async Task<IResult> Create(
        Guid groupId,
        CreatePostRequest request,
        HttpContext context,
        PhotoDbContext db,
        CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var gid = new GroupId(groupId);
        var group = await db.Groups.FirstOrDefaultAsync(g => g.Id == gid, ct);
        if (group is null) return Results.NotFound("Group not found.");
        if (!await db.GroupMemberships.AnyAsync(m => m.GroupId == gid && m.MemberId == memberId, ct))
            return Results.Forbid();

        var wid = new WorkId(request.WorkId);
        var work = await db.Works.FirstOrDefaultAsync(w => w.Id == wid, ct);
        if (work is null) return Results.NotFound("Work not found.");
        if (!work.IsOwnedBy(memberId)) return Results.Forbid();

        var versionId = request.VersionId is { } v ? new VersionId(v) : work.CurrentVersion.Id;
        var postsOfWorkInGroup = await db.Posts.Where(p => p.WorkId == wid && p.GroupId == gid).ToListAsync(ct);

        Post post;
        try
        {
            post = Post.Create(work, versionId, group, memberId,
                request.OwnerApproved, request.CritiqueRequested, new UtcTimestamp(DateTime.UtcNow), postsOfWorkInGroup);
        }
        catch (DuplicatePostException ex) { return Results.Conflict(ex.Message); }
        catch (PostRejectedException ex) { return Results.BadRequest(ex.Message); }

        db.Posts.Add(post);
        await db.SaveChangesAsync(ct);

        var response = await Query(db, db.Posts.Where(p => p.Id == post.Id), memberId).SingleAsync(ct);
        return Results.Created($"/posts/{post.Id.Id}", response);
    }

    /// <summary>Guests see only Owner Approved Posts; earlier Posts of a Follow-up are omitted unless the viewer can open them.</summary>
    private static async Task<IResult> ListForGroup(Guid groupId, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var gid = new GroupId(groupId);
        if (!await db.Groups.AnyAsync(g => g.Id == gid, ct)) return Results.NotFound();

        var viewer = await PostViewer.FromAsync(context, db, ct);
        var posts = db.Posts.Where(p => p.GroupId == gid).OpenableBy(db, viewer);

        return Results.Ok(await Query(db, posts, viewer.MemberId, pinnedFirst: true).ToListAsync(ct));
    }

    /// <summary>The Member's feed across the Groups they have joined.</summary>
    private static async Task<IResult> Feed(HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var viewer = await PostViewer.FromAsync(context, db, ct);
        var joined = db.GroupMemberships.Where(m => m.MemberId == memberId).Select(m => m.GroupId);
        var posts = db.Posts.Where(p => joined.Contains(p.GroupId)).OpenableBy(db, viewer);

        return Results.Ok(await Query(db, posts, memberId).Take(100).ToListAsync(ct));
    }

    /// <summary>
    /// Guests get 404 for anything they cannot open, as if it did not exist. A Member who cannot open an
    /// earlier Post of a Follow-up gets 403 with the latest Post's id, so the page can offer the Paid Tier prompt.
    /// </summary>
    /// <summary>
    /// Feed roll-up: Posts from every Group linked to this taxonomy node or any node below it, newest first.
    /// Nodes without Groups pass their descendants' Posts straight through, and a Group linked to nodes in
    /// both trees rolls up through each. Guests see Owner Approved Posts only; Follow-up visibility applies.
    /// </summary>
    private static async Task<IResult> TaxonomyFeed(
        string slug, int? page, int? pageSize, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var nodes = await db.TaxonomyNodes.ToListAsync(ct);
        var root = nodes.FirstOrDefault(n => n.Slug.Value == slug);
        if (root is null) return Results.NotFound();

        var nodeIds = nodes
            .Where(n => n.Id == root.Id || n.Path.Value.StartsWith(root.Path.Value + "/", StringComparison.Ordinal))
            .Select(n => n.Id)
            .ToList();
        var groupIds = db.GroupTaxonomies.Where(l => nodeIds.Contains(l.TaxonomyNodeId)).Select(l => l.GroupId);

        var viewer = await PostViewer.FromAsync(context, db, ct);
        var posts = db.Posts.Where(p => groupIds.Contains(p.GroupId)).OpenableBy(db, viewer);

        var size = Math.Clamp(pageSize ?? 24, 1, 100);
        var number = Math.Max(page ?? 1, 1);
        var total = await posts.CountAsync(ct);
        var items = await Query(db, posts, viewer.MemberId).Skip((number - 1) * size).Take(size).ToListAsync(ct);

        return Results.Ok(new TaxonomyFeedResponse(root.Slug.Value, root.Name, total, number, size, items));
    }

    private static async Task<IResult> Get(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var pid = new PostId(id);
        var viewer = await PostViewer.FromAsync(context, db, ct);
        var (post, gate) = await OpenAsync(db, pid, viewer, ct);
        if (gate is not null) return gate;

        return Results.Ok(await Query(db, db.Posts.Where(p => p.Id == post!.Id), viewer.MemberId).SingleAsync(ct));
    }

    /// <summary>
    /// Every Post of the same Work in the same Group, in Version order, with what this viewer may open.
    /// Posts that are gone (deleted, or their Version deleted) appear as "removed by owner".
    /// </summary>
    private static async Task<IResult> FollowUps(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var viewer = await PostViewer.FromAsync(context, db, ct);
        var (post, gate) = await OpenAsync(db, new PostId(id), viewer, ct);
        if (gate is not null) return gate;

        return Results.Ok(await FollowUpThread.BuildAsync(db, post!, viewer, ct));
    }

    /// <summary>The Post, or the response to send when this viewer may not open it.</summary>
    internal static async Task<(Post? Post, IResult? Gate)> OpenAsync(PhotoDbContext db, PostId id, PostViewer viewer, CancellationToken ct)
    {
        var post = await db.Posts.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (post is null || (viewer.IsGuest && !post.OwnerApproved)) return (null, Results.NotFound());
        if (await FollowUpVisibility.CanOpenAsync(db, id, viewer, ct)) return (post, null);
        if (viewer.IsGuest) return (null, Results.NotFound());

        var latest = await FollowUpThread.LatestPostIdAsync(db, post, ct);
        return (null, Results.Json(new PaidTierRequiredResponse(latest.Id, "Earlier Versions in a Follow-up are a Paid Tier feature."),
            statusCode: StatusCodes.Status403Forbidden));
    }

    /// <summary>The owner deletes their Post. The Work and its Versions are kept.</summary>
    private static async Task<IResult> Delete(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var pid = new PostId(id);
        var post = await db.Posts.FirstOrDefaultAsync(p => p.Id == pid, ct);
        if (post is null) return Results.NotFound();
        if (post.AuthorId != memberId) return Results.Forbid();

        db.Posts.Remove(post);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>A Group Admin removes any Post from the Group they were appointed to; a Site Admin from any Group.</summary>
    private static async Task<IResult> Remove(Guid groupId, Guid postId, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var gid = new GroupId(groupId);
        if (!await GroupAdminEndpoints.CanModerateAsync(context, db, gid, ct)) return Results.Forbid();

        var pid = new PostId(postId);
        var affected = await db.Posts.Where(p => p.Id == pid && p.GroupId == gid).ExecuteDeleteAsync(ct);
        return affected == 0 ? Results.NotFound() : Results.NoContent();
    }

    /// <summary>Any Member may Appreciate any Post; giving it twice changes nothing.</summary>
    private static async Task<IResult> Appreciate(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var pid = new PostId(id);
        var post = await db.Posts.FirstOrDefaultAsync(p => p.Id == pid, ct);
        if (post is null) return Results.NotFound();
        if (await db.Appreciations.AnyAsync(a => a.PostId == pid && a.MemberId == memberId, ct)) return Results.NoContent();

        var group = await db.Groups.SingleAsync(g => g.Id == post.GroupId, ct);
        try { db.Appreciations.Add(Appreciation.Give(post, group, memberId, new UtcTimestamp(DateTime.UtcNow))); }
        catch (InvalidOperationException ex) { return Results.Conflict(ex.Message); }

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>A Member revokes their own Appreciation; revoking one that was never given is a no-op.</summary>
    private static async Task<IResult> Unappreciate(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var pid = new PostId(id);
        if (!await db.Posts.AnyAsync(p => p.Id == pid, ct)) return Results.NotFound();

        await db.Appreciations.Where(a => a.PostId == pid && a.MemberId == memberId).ExecuteDeleteAsync(ct);
        return Results.NoContent();
    }

    /// <summary>
    /// Newest first; with <paramref name="pinnedFirst"/>, pinned Posts lead (a Group's own list).
    /// <paramref name="viewer"/> is null for guests.
    /// </summary>
    internal static IQueryable<PostResponse> Query(PhotoDbContext db, IQueryable<Post> posts, MemberId? viewer, bool pinnedFirst = false) =>
        from p in posts
        join v in db.WorkVersions on p.VersionId equals v.Id
        join w in db.Works on p.WorkId equals w.Id
        join u in db.Users on p.AuthorId equals u.Id
        join g in db.Groups on p.GroupId equals g.Id
        orderby pinnedFirst && p.PinnedAt != null descending, p.PostedAt descending
        select new PostResponse(
            p.Id.Id,
            u.Id.Id,
            u.DisplayName.Value,
            g.Id.Id,
            g.Name.Value,
            w.Id.Id,
            v.Id.Id,
            v.Number,
            v.MasterId.Value,
            v.ThumbnailId.Value,
            w.ShootingContext == null ? null : w.ShootingContext.Value,
            v.Note == null ? null : v.Note!.Value,
            p.CritiqueRequested,
            p.OwnerApproved,
            p.PinnedAt != null,
            db.Appreciations.Count(a => a.PostId == p.Id),
            viewer != null && db.Appreciations.Any(a => a.PostId == p.Id && a.MemberId == viewer),
            db.Critiques.Count(c => c.PostId == p.Id),
            new ExifResponse(v.Exif.ShutterSpeed, v.Exif.Aperture, v.Exif.Iso, v.Exif.FocalLength,
                v.Exif.Make, v.Exif.Model, v.Exif.DateShot),
            p.PostedAt.Value);
}
