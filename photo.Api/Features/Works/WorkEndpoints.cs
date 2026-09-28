using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Shared;
using photo.Domain.Features.ImageIngest;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Works;
using photo.Infrastructure.Data;
using photo.Infrastructure.Features.ImageIngest;

namespace photo.Api.Features.Works;

/// <summary>
/// Sharing a photo as a Work, and the owner-only Studio view of a Member's Works.
/// </summary>
public static class WorkEndpoints
{
    public static IEndpointRouteBuilder MapWorkEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/works").RequireAuthorization();

        group.MapPost("/", Share).DisableAntiforgery();
        group.MapGet("/mine", ListMine);
        group.MapGet("/{id:guid}", Get);
        group.MapMethods("/{id:guid}", ["PATCH"], Update);
        group.MapPost("/{id:guid}/versions", AddVersion).DisableAntiforgery();
        group.MapGet("/{id:guid}/deletion-cost", WorkDeletionCost);
        group.MapDelete("/{id:guid}", DeleteWork);
        group.MapGet("/{id:guid}/versions/{versionId:guid}/deletion-cost", VersionDeletionCost);
        group.MapDelete("/{id:guid}/versions/{versionId:guid}", DeleteVersion);

        return app;
    }

    private static async Task<IResult> Share(
        IFormFile? photo,
        [Microsoft.AspNetCore.Mvc.FromForm] string? shootingContext,
        HttpContext context,
        IImageIngestService ingest,
        PhotoDbContext db,
        CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();
        if (photo is null) return Results.BadRequest("A photo is required.");

        ShootingContext? sc;
        try { sc = ShootingContext.FromOptional(shootingContext); }
        catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }

        IngestResult result;
        try
        {
            await using var stream = photo.OpenReadStream();
            result = await ingest.IngestAsync(stream, memberId, ct);
        }
        catch (ImageValidationException ex)
        {
            return Results.BadRequest(ex.Message);
        }

        var work = Work.Share(memberId, result, sc, new UtcTimestamp(DateTime.UtcNow));
        db.Works.Add(work);
        await db.SaveChangesAsync(ct);

        return Results.Created($"/works/{work.Id.Id}", WorkResponse.From(work));
    }

    /// <summary>The owner uploads the next Version of a Work they chose; it becomes the current Version.</summary>
    private static async Task<IResult> AddVersion(
        Guid id,
        IFormFile? photo,
        [Microsoft.AspNetCore.Mvc.FromForm] string? versionNote,
        HttpContext context,
        IImageIngestService ingest,
        PhotoDbContext db,
        CancellationToken ct)
    {
        var (work, error) = await LoadOwnedAsync(id, context, db, ct);
        if (error is not null) return error;
        if (photo is null) return Results.BadRequest("A photo is required.");

        VersionNote? note;
        try { note = VersionNote.FromOptional(versionNote); }
        catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }

        IngestResult result;
        try
        {
            await using var stream = photo.OpenReadStream();
            result = await ingest.IngestAsync(stream, work!.OwnerId, ct);
        }
        catch (ImageValidationException ex)
        {
            return Results.BadRequest(ex.Message);
        }

        var version = work.AddVersion(result, note, new UtcTimestamp(DateTime.UtcNow));
        await db.SaveChangesAsync(ct);

        var postCounts = await PostCountsAsync(db, [work.Id], ct);
        return Results.Created($"/works/{work.Id.Id}/versions/{version.Number}", WorkResponse.From(work, postCounts.GetValueOrDefault(work.Id)));
    }

    /// <summary>What deleting the whole Work would take with it, for the owner to confirm.</summary>
    private static async Task<IResult> WorkDeletionCost(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var (work, error) = await LoadOwnedAsync(id, context, db, ct);
        if (error is not null) return error;

        return Results.Ok(await DeletionCostAsync(db, work!.Versions.Select(v => v.Id).ToList(), ct));
    }

    /// <summary>What deleting one Version would take with it. Deleting the only Version deletes the Work.</summary>
    private static async Task<IResult> VersionDeletionCost(
        Guid id, Guid versionId, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var (work, error) = await LoadOwnedAsync(id, context, db, ct);
        if (error is not null) return error;

        var vid = new VersionId(versionId);
        if (work!.Versions.All(v => v.Id != vid)) return Results.NotFound();

        return Results.Ok(await DeletionCostAsync(db, [vid], ct) with { DeletesWork = work.Versions.Count == 1 });
    }

    /// <summary>Deletes the Work with every Version and Post, then its stored images. Local files are never touched.</summary>
    private static async Task<IResult> DeleteWork(
        Guid id, HttpContext context, PhotoDbContext db, IBlobStorageService blobs, ILoggerFactory logs, CancellationToken ct)
    {
        var (work, error) = await LoadOwnedAsync(id, context, db, ct);
        if (error is not null) return error;

        var images = work!.Versions.SelectMany(v => new[] { v.MasterId, v.ThumbnailId }).ToList();
        db.Works.Remove(work);
        await db.SaveChangesAsync(ct);

        await DeleteImagesAsync(blobs, images, logs, ct);
        return Results.NoContent();
    }

    /// <summary>
    /// Deletes one Version with its Posts (and their Critiques and Appreciation). Returns the Work, whose
    /// previous Version is now current; deleting the only Version deletes the Work (204).
    /// </summary>
    private static async Task<IResult> DeleteVersion(
        Guid id, Guid versionId, HttpContext context, PhotoDbContext db, IBlobStorageService blobs, ILoggerFactory logs,
        CancellationToken ct)
    {
        var (work, error) = await LoadOwnedAsync(id, context, db, ct);
        if (error is not null) return error;

        var vid = new VersionId(versionId);
        var version = work!.Versions.FirstOrDefault(v => v.Id == vid);
        if (version is null) return Results.NotFound();

        var deletesWork = work.Versions.Count == 1;
        if (deletesWork) db.Works.Remove(work);
        else work.RemoveVersion(vid);
        await db.SaveChangesAsync(ct);

        await DeleteImagesAsync(blobs, [version.MasterId, version.ThumbnailId], logs, ct);
        if (deletesWork) return Results.NoContent();

        var postCounts = await PostCountsAsync(db, [work.Id], ct);
        return Results.Ok(WorkResponse.From(work, postCounts.GetValueOrDefault(work.Id)));
    }

    private static async Task<DeletionCostResponse> DeletionCostAsync(PhotoDbContext db, List<VersionId> versionIds, CancellationToken ct)
    {
        var posts = await (from p in db.Posts
                           join g in db.Groups on p.GroupId equals g.Id
                           where versionIds.Contains(p.VersionId)
                           select new
                           {
                               GroupId = g.Id.Id,
                               GroupName = g.Name.Value,
                               Critiques = db.Critiques.Count(c => c.PostId == p.Id),
                               Appreciations = db.Appreciations.Count(a => a.PostId == p.Id),
                           }).ToListAsync(ct);

        var groups = posts
            .GroupBy(p => (p.GroupId, p.GroupName))
            .Select(g => new GroupDeletionCostResponse(g.Key.GroupId, g.Key.GroupName, g.Count(), g.Sum(p => p.Critiques)))
            .OrderBy(g => g.GroupName)
            .ToList();

        return new DeletionCostResponse(versionIds.Count, posts.Count, posts.Sum(p => p.Critiques), posts.Sum(p => p.Appreciations),
            groups, DeletesWork: false);
    }

    /// <summary>
    /// Runs after the database commit. A failure leaves an orphaned blob, which is logged rather than
    /// failing a deletion the owner has already been told succeeded.
    /// </summary>
    private static async Task DeleteImagesAsync(IBlobStorageService blobs, List<BlobId> images, ILoggerFactory logs, CancellationToken ct)
    {
        foreach (var image in images)
        {
            try { await blobs.DeleteAsync(image, ct); }
            catch (Exception ex)
            {
                logs.CreateLogger(nameof(WorkEndpoints)).LogWarning(ex, "Could not delete image {BlobId} of a deleted Version", image.Value);
            }
        }
    }

    private static async Task<IResult> ListMine(HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var works = await db.Works
            .Where(w => w.OwnerId == memberId)
            .OrderByDescending(w => w.CreatedAt)
            .ToListAsync(ct);

        var postCounts = await PostCountsAsync(db, works.Select(w => w.Id).ToList(), ct);
        return Results.Ok(works.Select(w => WorkResponse.From(w, postCounts.GetValueOrDefault(w.Id))).ToList());
    }

    private static async Task<IResult> Get(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var (work, error) = await LoadOwnedAsync(id, context, db, ct);
        if (error is not null) return error;

        var postCounts = await PostCountsAsync(db, [work!.Id], ct);
        return Results.Ok(WorkResponse.From(work, postCounts.GetValueOrDefault(work.Id)));
    }

    private static async Task<IResult> Update(
        Guid id,
        UpdateWorkRequest request,
        HttpContext context,
        PhotoDbContext db,
        CancellationToken ct)
    {
        var (work, error) = await LoadOwnedAsync(id, context, db, ct);
        if (error is not null) return error;

        try { work!.UpdateShootingContext(ShootingContext.FromOptional(request.ShootingContext)); }
        catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }

        await db.SaveChangesAsync(ct);
        var postCounts = await PostCountsAsync(db, [work.Id], ct);
        return Results.Ok(WorkResponse.From(work, postCounts.GetValueOrDefault(work.Id)));
    }

    private static async Task<Dictionary<WorkId, int>> PostCountsAsync(
        PhotoDbContext db, List<WorkId> workIds, CancellationToken ct) =>
        (await db.Posts
            .Where(p => workIds.Contains(p.WorkId))
            .GroupBy(p => p.WorkId)
            .Select(g => new { WorkId = g.Key, Count = g.Count() })
            .ToListAsync(ct))
        .ToDictionary(x => x.WorkId, x => x.Count);

    /// <summary>The Studio is owner-only: another Member's Work is 403, a missing one 404.</summary>
    internal static async Task<(Work? Work, IResult? Error)> LoadOwnedAsync(
        Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return (null, Results.Unauthorized());

        var workId = new WorkId(id);
        var work = await db.Works.FirstOrDefaultAsync(w => w.Id == workId, ct);
        if (work is null) return (null, Results.NotFound());
        if (!work.IsOwnedBy(memberId)) return (null, Results.Forbid());

        return (work, null);
    }
}
