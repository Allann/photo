using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Shared;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Shared;
using photo.Infrastructure.Data;
using photo.Infrastructure.Features.Groups;

namespace photo.Api.Features.Groups;

/// <summary>
/// The Group lifecycle: Active → Dormant after 90 days below the member threshold (automatic),
/// Dormant → Active when membership recovers or a Group Admin is appointed, Dormant → Archived by the Site Admin.
/// </summary>
public static class GroupLifecycle
{
    public static IEndpointRouteBuilder MapGroupLifecycleEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/admin/groups/{id:guid}/archive", Archive).RequireAuthorization(p => p.RequireRole("SiteAdmin"));
        return app;
    }

    /// <summary>Runs the daily check on every Active and Dormant Group. Archived Groups are terminal.</summary>
    public static async Task RunDailyCheckAsync(PhotoDbContext db, DateOnly today, CancellationToken ct)
    {
        var ids = await db.Groups.Where(g => !(g is ArchivedGroup)).Select(g => g.Id).ToListAsync(ct);
        foreach (var id in ids) await CheckGroupAsync(db, id, today, ct);
    }

    /// <summary>The daily check for one Group, as of <paramref name="today"/>. Returns the Group's state afterwards.</summary>
    public static async Task<Group> CheckGroupAsync(PhotoDbContext db, GroupId id, DateOnly today, CancellationToken ct)
    {
        var group = await db.Groups.SingleAsync(g => g.Id == id, ct);
        var members = await db.GroupMemberships.CountAsync(m => m.GroupId == id, ct);

        var next = group switch
        {
            ActiveGroup active => active.CheckMembership(members, today),
            DormantGroup dormant => dormant.CheckMembership(members),
            _ => group,
        };

        if (ReferenceEquals(next, group)) await db.SaveChangesAsync(ct);
        else await db.SaveTransitionAsync(group, next, ct);
        return next;
    }

    /// <summary>Appointing a Group Admin to a Dormant Group brings it back to Active.</summary>
    internal static async Task ReactivateIfDormantAsync(PhotoDbContext db, Group group, CancellationToken ct)
    {
        if (group is DormantGroup dormant) await db.SaveTransitionAsync(dormant, dormant.Reactivate(), ct);
    }

    /// <summary>Only a Dormant Group can be archived. Its content stays readable; nothing new can be added.</summary>
    private static async Task<IResult> Archive(Guid id, HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var siteAdmin = context.GetMemberId();
        if (siteAdmin is null) return Results.Unauthorized();

        var gid = new GroupId(id);
        var group = await db.Groups.FirstOrDefaultAsync(g => g.Id == gid, ct);
        if (group is null) return Results.NotFound();
        if (group is not DormantGroup dormant)
            return Results.Conflict(group is ArchivedGroup ? "The Group is already Archived." : "Only a Dormant Group can be archived.");

        await db.SaveTransitionAsync(dormant, dormant.Archive(siteAdmin, new UtcTimestamp(DateTime.UtcNow)), ct);
        return Results.NoContent();
    }
}

/// <summary>Runs the Group lifecycle check once a day.</summary>
internal sealed class GroupLifecycleWorker(IServiceScopeFactory scopes, ILogger<GroupLifecycleWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromDays(1));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<PhotoDbContext>();
                await GroupLifecycle.RunDailyCheckAsync(db, DateOnly.FromDateTime(DateTime.UtcNow), stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "The daily Group lifecycle check failed; retrying tomorrow");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
