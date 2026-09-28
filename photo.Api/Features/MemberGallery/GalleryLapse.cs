using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Shared;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Works;
using photo.Infrastructure.Data;

namespace photo.Api.Features.MemberGallery;

public sealed record LapseStatusResponse(
    string State,
    DateTime? GraceEndsAt,
    IReadOnlyList<Guid> KeptWorkIds,
    int SuspendedWorkCount,
    bool CanRestore,
    int KeepLimit);

public sealed record KeepAfterLapseRequest(IReadOnlyList<Guid> WorkIds);

/// <summary>
/// The Member Gallery side of a Paid Tier lapse (see <see cref="PaidTierLapse"/>): the grace-period picker,
/// applying expired lapses, and "Restore previous gallery" after renewing.
/// </summary>
public static class GalleryLapse
{
    public static IEndpointRouteBuilder MapGalleryLapseEndpoints(this IEndpointRouteBuilder app)
    {
        var mine = app.MapGroup("/members/me/gallery").RequireAuthorization();
        mine.MapGet("/lapse", Status);
        mine.MapPut("/keep", Keep);
        mine.MapPost("/restore", Restore);
        return app;
    }

    /// <summary>
    /// Applies every lapse whose grace period has ended. Idempotent: a gallery already within the
    /// Free Tier limit is left alone. Returns how many Works were taken out of galleries.
    /// </summary>
    public static async Task<int> ApplyDueAsync(PhotoDbContext db, UtcTimestamp now, CancellationToken ct)
    {
        var endedBefore = now.Value - PaidTierLapse.GracePeriod;
        var due = await db.Users
            .Where(u => EF.Property<DateTime?>(u, "_paidTierSince") == null
                && EF.Property<DateTime?>(u, "_paidTierEndedAt") <= endedBefore)
            .Where(u => db.Works.Count(w => w.OwnerId == u.Id && w.Exhibit != null) > ExhibitLimit.FreeTier)
            .Select(u => u.Id)
            .ToListAsync(ct);

        var suspended = 0;
        foreach (var memberId in due)
        {
            var exhibited = await db.Works.Where(w => w.OwnerId == memberId && w.Exhibit != null).ToListAsync(ct);
            suspended += PaidTierLapse.Apply(exhibited).Count;
        }

        await db.SaveChangesAsync(ct);
        return suspended;
    }

    private static async Task<IResult> Status(HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var (member, error) = await MemberAsync(context, db, ct);
        if (error is not null) return error;

        var now = new UtcTimestamp(DateTime.UtcNow);
        var works = await db.Works
            .Where(w => w.OwnerId == member!.Id && (w.KeepAfterLapse || w.SuspendedExhibit != null))
            .ToListAsync(ct);
        var suspended = works.Count(w => w.SuspendedExhibit is not null);

        var state = member!.IsPaidTier ? "none"
            : PaidTierLapse.InGrace(member.Tier, now) ? "grace"
            : PaidTierLapse.GraceOver(member.Tier, now) ? "lapsed"
            : "none";

        return Results.Ok(new LapseStatusResponse(
            state,
            state == "grace" ? PaidTierLapse.GraceEndsAt(member.Tier)!.Value : null,
            works.Where(w => w.KeepAfterLapse).Select(w => w.Id.Id).ToList(),
            suspended,
            member.IsPaidTier && suspended > 0,
            ExhibitLimit.FreeTier));
    }

    /// <summary>During the grace period, the Member picks up to 10 Exhibited Works to keep; the pick replaces any earlier one.</summary>
    private static async Task<IResult> Keep(KeepAfterLapseRequest request, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var (member, error) = await MemberAsync(context, db, ct);
        if (error is not null) return error;
        if (!PaidTierLapse.InGrace(member!.Tier, new UtcTimestamp(DateTime.UtcNow)))
            return Results.Conflict("You can choose Works to keep only during the grace period after your Paid Tier ends.");

        var chosen = (request.WorkIds ?? []).Distinct().ToList();
        if (chosen.Count > ExhibitLimit.FreeTier)
            return Results.BadRequest($"Choose at most {ExhibitLimit.FreeTier} Works.");

        var exhibited = await db.Works.Where(w => w.OwnerId == member.Id && w.Exhibit != null).ToListAsync(ct);
        if (chosen.Any(id => exhibited.All(w => w.Id.Id != id)))
            return Results.BadRequest("Choose from your Exhibited Works.");

        foreach (var work in exhibited) work.ChooseToKeepAfterLapse(chosen.Contains(work.Id.Id));
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>After renewing, re-Exhibits the Works a lapse took out, in their old places.</summary>
    private static async Task<IResult> Restore(HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var (member, error) = await MemberAsync(context, db, ct);
        if (error is not null) return error;
        if (!member!.IsPaidTier)
            return Results.Json(new { message = "Renew your Paid Tier to restore your previous gallery." }, statusCode: StatusCodes.Status403Forbidden);

        var suspended = await db.Works.Where(w => w.OwnerId == member.Id && w.SuspendedExhibit != null).ToListAsync(ct);
        foreach (var work in suspended) work.RestoreExhibit();
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { restored = suspended.Count });
    }

    private static async Task<(AppUser? Member, IResult? Error)> MemberAsync(HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return (null, Results.Unauthorized());
        var member = await db.Users.FirstOrDefaultAsync(u => u.Id == memberId, ct);
        return member is null ? (null, Results.Unauthorized()) : (member, null);
    }
}

/// <summary>Applies expired Paid Tier lapses once an hour.</summary>
internal sealed class GalleryLapseWorker(IServiceScopeFactory scopes, ILogger<GalleryLapseWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<PhotoDbContext>();
                var suspended = await GalleryLapse.ApplyDueAsync(db, new UtcTimestamp(DateTime.UtcNow), stoppingToken);
                if (suspended > 0) logger.LogInformation("Paid Tier lapse took {Count} Works out of Member Galleries", suspended);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Applying Paid Tier lapses failed; retrying next interval");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
