using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Shared;
using photo.Domain.Features.ImageIngest;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Works;
using photo.Infrastructure.Data;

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
