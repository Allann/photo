using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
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
        app.MapGet("/posts/{id:guid}", Get);
        app.MapDelete("/posts/{id:guid}", Delete).RequireAuthorization();
        app.MapDelete("/admin/groups/{groupId:guid}/posts/{postId:guid}", Remove)
            .RequireAuthorization(p => p.RequireRole("GroupAdmin", "SiteAdmin"));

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

        Post post;
        try
        {
            post = Post.Create(work, versionId, group, memberId,
                request.OwnerApproved, request.CritiqueRequested, new UtcTimestamp(DateTime.UtcNow));
        }
        catch (PostRejectedException ex) { return Results.BadRequest(ex.Message); }

        db.Posts.Add(post);
        await db.SaveChangesAsync(ct);

        var response = await Query(db, db.Posts.Where(p => p.Id == post.Id)).SingleAsync(ct);
        return Results.Created($"/posts/{post.Id.Id}", response);
    }

    /// <summary>Signed-in Members see every Post; guests only Owner Approved ones.</summary>
    private static async Task<IResult> ListForGroup(Guid groupId, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var gid = new GroupId(groupId);
        if (!await db.Groups.AnyAsync(g => g.Id == gid, ct)) return Results.NotFound();

        var posts = db.Posts.Where(p => p.GroupId == gid);
        if (context.GetMemberId() is null) posts = posts.Where(p => p.OwnerApproved);

        return Results.Ok(await Query(db, posts).ToListAsync(ct));
    }

    /// <summary>The Member's feed across the Groups they have joined.</summary>
    private static async Task<IResult> Feed(HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var joined = db.GroupMemberships.Where(m => m.MemberId == memberId).Select(m => m.GroupId);
        var posts = db.Posts.Where(p => joined.Contains(p.GroupId));

        return Results.Ok(await Query(db, posts).Take(100).ToListAsync(ct));
    }

    private static async Task<IResult> Get(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var pid = new PostId(id);
        var post = await Query(db, db.Posts.Where(p => p.Id == pid)).SingleOrDefaultAsync(ct);

        // A Post without Owner Approval does not exist as far as guests are concerned.
        if (post is null || (!post.OwnerApproved && context.GetMemberId() is null)) return Results.NotFound();
        return Results.Ok(post);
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

    /// <summary>
    /// A Group Admin removes any Post from their Group. Until per-Group admin assignment exists,
    /// "their Group" means a Group the GroupAdmin-role holder belongs to; a Site Admin may remove from any Group.
    /// </summary>
    private static async Task<IResult> Remove(Guid groupId, Guid postId, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var gid = new GroupId(groupId);
        if (!context.User.IsInRole("SiteAdmin")
            && !await db.GroupMemberships.AnyAsync(m => m.GroupId == gid && m.MemberId == memberId, ct))
            return Results.Forbid();

        var pid = new PostId(postId);
        var affected = await db.Posts.Where(p => p.Id == pid && p.GroupId == gid).ExecuteDeleteAsync(ct);
        return affected == 0 ? Results.NotFound() : Results.NoContent();
    }

    /// <summary>Newest first.</summary>
    internal static IQueryable<PostResponse> Query(PhotoDbContext db, IQueryable<Post> posts) =>
        from p in posts
        join v in db.WorkVersions on p.VersionId equals v.Id
        join w in db.Works on p.WorkId equals w.Id
        join u in db.Users on p.AuthorId equals u.Id
        join g in db.Groups on p.GroupId equals g.Id
        orderby p.PostedAt descending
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
            v.Note == null ? null : v.Note.Value,
            p.CritiqueRequested,
            p.OwnerApproved,
            0,
            new ExifResponse(v.Exif.ShutterSpeed, v.Exif.Aperture, v.Exif.Iso, v.Exif.FocalLength,
                v.Exif.Make, v.Exif.Model, v.Exif.DateShot),
            p.PostedAt.Value);
}
