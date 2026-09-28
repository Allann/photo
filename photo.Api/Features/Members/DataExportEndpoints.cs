using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Shared;
using photo.Domain.Features.Critiques;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Moderation;
using photo.Domain.Features.Shared;
using photo.Infrastructure.Data;
using photo.Infrastructure.Features.ImageIngest;

namespace photo.Api.Features.Members;

/// <summary>Where a Member's latest data export stands. <see cref="DownloadUrl"/> is set once it is ready.</summary>
public sealed record DataExportResponse(Guid Id, string Status, DateTime RequestedAt, DateTime? ReadyAt, string? DownloadUrl);

/// <summary>
/// Data export (Australian Privacy Act 1988): a JSON copy of all the personal data held about the Member,
/// generated in the background and downloaded as a file.
/// </summary>
public static class DataExportEndpoints
{
    public const string DownloadPath = "/members/me/data-export/file";

    public static IEndpointRouteBuilder MapDataExportEndpoints(this IEndpointRouteBuilder app)
    {
        var mine = app.MapGroup("/members/me/data-export").RequireAuthorization();
        mine.MapPost("/", Request);
        mine.MapGet("/", Latest);
        mine.MapGet("/file", Download);
        return app;
    }

    private static async Task<IResult> Request(HttpContext context, PhotoDbContext db, DataExportQueue queue, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var export = DataExport.Request(memberId, new UtcTimestamp(DateTime.UtcNow));
        db.DataExports.Add(export);
        await db.SaveChangesAsync(ct);
        await queue.EnqueueAsync(export.Id, ct);

        return Results.Accepted("/members/me/data-export", ToResponse(export));
    }

    private static async Task<IResult> Latest(HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var export = await db.DataExports.Where(e => e.MemberId == memberId).OrderByDescending(e => e.RequestedAt).FirstOrDefaultAsync(ct);
        return export is null ? Results.NotFound() : Results.Ok(ToResponse(export));
    }

    private static async Task<IResult> Download(HttpContext context, PhotoDbContext db, IBlobStorageService blobs, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var export = await db.DataExports.Where(e => e.MemberId == memberId && e.File != null)
            .OrderByDescending(e => e.RequestedAt).FirstOrDefaultAsync(ct);
        if (export is null) return Results.NotFound();

        var stream = await blobs.OpenReadAsync(export.File!.BlobId, ct);
        if (stream is null) return Results.NotFound();
        context.Response.Headers.CacheControl = "no-store";
        return Results.Stream(stream, "application/json", $"talovyn-data-export-{export.File.CompletedAt.Value:yyyy-MM-dd}.json");
    }

    private static DataExportResponse ToResponse(DataExport e) =>
        new(e.Id.Id, e.IsReady ? "ready" : "pending", e.RequestedAt.Value, e.File?.CompletedAt.Value, e.IsReady ? DownloadPath : null);
}

/// <summary>Exports waiting to be written.</summary>
public sealed class DataExportQueue
{
    private readonly Channel<DataExportId> _channel = Channel.CreateUnbounded<DataExportId>();

    public ValueTask EnqueueAsync(DataExportId id, CancellationToken ct) => _channel.Writer.WriteAsync(id, ct);

    public IAsyncEnumerable<DataExportId> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}

/// <summary>Writes queued exports; on start it re-queues any left pending by a restart.</summary>
internal sealed class DataExportWorker(DataExportQueue queue, IServiceScopeFactory scopes, ILogger<DataExportWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<PhotoDbContext>();
            foreach (var id in await db.DataExports.Where(e => e.File == null).Select(e => e.Id).ToListAsync(stoppingToken))
                await queue.EnqueueAsync(id, stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not re-queue pending data exports");
        }

        await foreach (var id in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await DataExportWriter.WriteAsync(
                    scope.ServiceProvider.GetRequiredService<PhotoDbContext>(),
                    scope.ServiceProvider.GetRequiredService<IBlobStorageService>(),
                    id, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Data export {ExportId} failed", id.Id);
            }
        }
    }
}

/// <summary>Gathers every category of personal data held about a Member into one JSON document.</summary>
internal static class DataExportWriter
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static async Task WriteAsync(PhotoDbContext db, IBlobStorageService blobs, DataExportId id, CancellationToken ct)
    {
        var export = await db.DataExports.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (export is null || export.IsReady) return;

        var document = await GatherAsync(db, export.MemberId, ct);
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(document, Json));
        var blob = await blobs.UploadAsync(new MemoryStream(bytes), $"exports/{export.MemberId.Id}/{id.Id}.json", "application/json", ct);

        export.Complete(blob, new UtcTimestamp(DateTime.UtcNow));
        await db.SaveChangesAsync(ct);
    }

    public static async Task<object> GatherAsync(PhotoDbContext db, MemberId id, CancellationToken ct)
    {
        var user = await db.Users.SingleAsync(u => u.Id == id, ct);
        var works = await db.Works.Where(w => w.OwnerId == id).ToListAsync(ct);
        var series = await db.Series.Where(s => s.OwnerId == id).ToListAsync(ct);
        var critiques = await db.Critiques.Where(c => c.CriticId == id).ToListAsync(ct);
        var reports = await db.Reports.Where(r => r.ReporterId == id).ToListAsync(ct);

        return new
        {
            exportedAt = DateTime.UtcNow,
            profile = new
            {
                memberId = user.Id.Id,
                alias = user.DisplayName.Value,
                email = user.Email,
                editingSoftwarePreference = user.EditingSoftwarePreference,
                tier = user.Tier.Name,
                createdAt = user.CreatedAt.Value,
            },
            works = works.Select(w => new
            {
                id = w.Id.Id,
                shootingContext = w.ShootingContext?.Value,
                createdAt = w.CreatedAt.Value,
                exhibited = w.Exhibit is not null,
                versions = w.Versions.Select(v => new
                {
                    id = v.Id.Id,
                    number = v.Number,
                    versionNote = v.Note?.Value,
                    createdAt = v.CreatedAt.Value,
                    masterImage = v.MasterId.Value,
                    thumbnailImage = v.ThumbnailId.Value,
                    exif = v.Exif,
                }),
            }),
            series = series.Select(s => new
            {
                id = s.Id.Id,
                name = s.Name.Value,
                description = s.Description?.Value,
                workIds = s.Entries.Select(e => e.WorkId.Id),
            }),
            posts = await (from p in db.Posts
                           join g in db.Groups on p.GroupId equals g.Id
                           where p.AuthorId == id
                           select new
                           {
                               id = p.Id.Id,
                               groupId = g.Id.Id,
                               groupName = g.Name.Value,
                               workId = p.WorkId.Id,
                               versionId = p.VersionId.Id,
                               ownerApproved = p.OwnerApproved,
                               critiqueRequested = p.CritiqueRequested,
                               postedAt = p.PostedAt.Value,
                           }).ToListAsync(ct),
            critiquesGiven = critiques.Select(c => new
            {
                id = c.Id.Id,
                postId = c.PostId.Id,
                text = c.Text?.Value,
                scores = c.Scores.ToDictionary(s => s.CriterionCode, s => s.Score.Value),
                submittedAt = c.SubmittedAt.Value,
            }),
            appreciationsGiven = await db.Appreciations.Where(a => a.MemberId == id)
                .Select(a => new { postId = a.PostId.Id, givenAt = a.GivenAt.Value }).ToListAsync(ct),
            groupMemberships = await (from m in db.GroupMemberships
                                      join g in db.Groups on m.GroupId equals g.Id
                                      where m.MemberId == id
                                      select new { groupId = g.Id.Id, groupName = g.Name.Value, joinedAt = m.JoinedAt.Value }).ToListAsync(ct),
            groupAdminAppointments = await db.GroupAdmins.Where(a => a.MemberId == id)
                .Select(a => new { groupId = a.GroupId.Id, appointedAt = a.AppointedAt.Value }).ToListAsync(ct),
            eventRsvps = (await db.EventRsvps.Where(r => r.MemberId == id).ToListAsync(ct))
                .Select(r => new { eventId = r.EventId.Id, answer = r.Answer.Code, respondedAt = r.RespondedAt.Value }),
            shootInvitesHosted = (await db.ShootInvites.Where(i => i.HostId == id).ToListAsync(ct))
                .Select(i => new { id = i.Id.Id, groupId = i.GroupId.Id, where = i.Where.Value, on = i.On, note = i.Note?.Value }),
            shootInviteAnswers = (await db.ShootInviteAnswers.Where(a => a.MemberId == id).ToListAsync(ct))
                .Select(a => new { shootInviteId = a.InviteId.Id, coming = a.Coming, answeredAt = a.AnsweredAt.Value }),
            reportsFiled = reports.Select(r => new
            {
                id = r.Id.Id,
                target = r is CritiqueReport ? "critique" : "post",
                reason = r.Reason.Value,
                reportedAt = r.ReportedAt.Value,
            }),
        };
    }
}
