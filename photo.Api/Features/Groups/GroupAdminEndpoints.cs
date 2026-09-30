using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Shared;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Infrastructure.Data;

namespace photo.Api.Features.Groups;

public sealed record GroupAdminResponse(Guid MemberId, string Alias, DateTime AppointedAt);

/// <summary>
/// A Group as the Site Admin oversees it, with its lifecycle status. <see cref="HasGroupAdmin"/> false flags an
/// unmoderated Group; <see cref="BelowThresholdSince"/> shows an Active Group's dormancy timer.
/// </summary>
public sealed record AdminGroupResponse(
    Guid Id,
    string Name,
    string Status,
    int MemberCount,
    int MemberThreshold,
    DateOnly? BelowThresholdSince,
    DateOnly? DormantSince,
    IReadOnlyList<GroupAdminResponse> Admins,
    bool HasGroupAdmin,
    IReadOnlyList<Guid> TaxonomyNodeIds);

/// <summary>A former Group Admin who has renewed the Paid Tier: the Site Admin may re-appoint them in one step.</summary>
public sealed record GroupAdminRenewalResponse(Guid GroupId, string GroupName, Guid MemberId, string Alias, DateTime LapsedAt);

/// <summary>Group Admin appointments (ADR-0010): Site Admin only, Paid Tier Members only, one Group at a time.</summary>
public static class GroupAdminEndpoints
{
    public static IEndpointRouteBuilder MapGroupAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/admin").RequireAuthorization(p => p.RequireRole("SiteAdmin"));
        admin.MapGet("/groups", List);
        admin.MapPut("/groups/{groupId:guid}/admins/{memberId:guid}", Appoint);
        admin.MapDelete("/groups/{groupId:guid}/admins/{memberId:guid}", Dismiss);
        admin.MapGet("/group-admin-renewals", Renewals);
        return app;
    }

    /// <summary>Every Group with its Group Admins; <c>?withoutGroupAdmin=true</c> lists only unmoderated Groups.</summary>
    private static async Task<IResult> List(bool? withoutGroupAdmin, PhotoDbContext db, CancellationToken ct)
    {
        var groups = await db.Groups.Include(g => g.TaxonomyLinks).ToListAsync(ct);
        var memberCounts = await db.GroupMemberships.GroupBy(m => m.GroupId)
            .Select(g => new { GroupId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.GroupId, x => x.Count, ct);
        var admins = await (from a in db.GroupAdmins
                            join u in db.Users on a.MemberId equals u.Id
                            select new { a.GroupId, u.Id, Alias = u.DisplayName.Value, a.AppointedAt }).ToListAsync(ct);

        var result = groups
            .Select(g =>
            {
                var theirs = admins.Where(a => a.GroupId == g.Id)
                    .Select(a => new GroupAdminResponse(a.Id.Id, a.Alias, a.AppointedAt.Value)).ToList();
                return new AdminGroupResponse(
                    g.Id.Id,
                    g.Name.Value,
                    GroupEndpoints.StatusOf(g),
                    memberCounts.GetValueOrDefault(g.Id),
                    g.MemberThreshold.Value,
                    (g as ActiveGroup)?.BelowThresholdSince,
                    g switch { DormantGroup d => d.DormantSince, ArchivedGroup a => a.DormantSince, _ => null },
                    theirs,
                    theirs.Count > 0,
                    g.TaxonomyLinks.Select(l => l.TaxonomyNodeId.Id).ToList());
            })
            .Where(g => withoutGroupAdmin != true || !g.HasGroupAdmin)
            .OrderBy(g => g.HasGroupAdmin)
            .ThenBy(g => g.Name)
            .ToList();

        return Results.Ok(result);
    }

    private static async Task<IResult> Appoint(Guid groupId, Guid memberId, PhotoDbContext db, CancellationToken ct)
    {
        var gid = new GroupId(groupId);
        var mid = new MemberId(memberId);
        var group = await db.Groups.FirstOrDefaultAsync(g => g.Id == gid, ct);
        var member = await db.Users.FirstOrDefaultAsync(u => u.Id == mid, ct);
        if (group is null || member is null) return Results.NotFound();
        if (await db.GroupAdmins.AnyAsync(a => a.GroupId == gid && a.MemberId == mid, ct)) return Results.NoContent();

        try { db.GroupAdmins.Add(GroupAdmin.Appoint(group, member, new UtcTimestamp(DateTime.UtcNow))); }
        catch (GroupAdminRejectedException ex) { return Results.UnprocessableEntity(ex.Message); }

        // Re-appointing a renewed former Group Admin settles their renewal prompt.
        await db.LapsedGroupAdmins.Where(l => l.GroupId == gid && l.MemberId == mid).ExecuteDeleteAsync(ct);
        await db.SaveChangesAsync(ct);
        await GroupLifecycle.ReactivateIfDormantAsync(db, group, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> Dismiss(Guid groupId, Guid memberId, PhotoDbContext db, CancellationToken ct)
    {
        var gid = new GroupId(groupId);
        var mid = new MemberId(memberId);
        var affected = await db.GroupAdmins.Where(a => a.GroupId == gid && a.MemberId == mid).ExecuteDeleteAsync(ct);
        return affected == 0 ? Results.NotFound() : Results.NoContent();
    }

    /// <summary>Former Group Admins whose Paid Tier is active again, and who have not been re-appointed.</summary>
    private static async Task<IResult> Renewals(PhotoDbContext db, CancellationToken ct)
    {
        var lapsed = await (from l in db.LapsedGroupAdmins
                            join u in db.Users on l.MemberId equals u.Id
                            join g in db.Groups on l.GroupId equals g.Id
                            select new { Lapse = l, User = u, GroupName = g.Name.Value }).ToListAsync(ct);

        return Results.Ok(lapsed
            .Where(x => x.User.IsPaidTier)
            .Select(x => new GroupAdminRenewalResponse(
                x.Lapse.GroupId.Id, x.GroupName, x.User.Id.Id, x.User.DisplayName.Value, x.Lapse.LapsedAt.Value))
            .OrderBy(r => r.LapsedAt)
            .ToList());
    }

    /// <summary>
    /// Ends every Group Admin appointment the Member holds, the moment their Paid Tier ends. The caller saves.
    /// </summary>
    internal static async Task LapseAppointmentsAsync(PhotoDbContext db, MemberId memberId, UtcTimestamp now, CancellationToken ct)
    {
        var appointments = await db.GroupAdmins.Where(a => a.MemberId == memberId).ToListAsync(ct);
        foreach (var appointment in appointments)
        {
            db.GroupAdmins.Remove(appointment);
            var gid = appointment.GroupId;
            await db.LapsedGroupAdmins.Where(l => l.GroupId == gid && l.MemberId == memberId).ExecuteDeleteAsync(ct);
            db.LapsedGroupAdmins.Add(appointment.Lapse(now));
        }
    }

    /// <summary>
    /// Whether the caller may moderate the Group: the Site Admin anywhere, or an appointed Group Admin of this
    /// Group who still holds the Paid Tier (checked on every request, so powers end the moment it lapses).
    /// </summary>
    internal static async Task<bool> CanModerateAsync(HttpContext context, PhotoDbContext db, GroupId groupId, CancellationToken ct)
    {
        if (context.User.IsInRole("SiteAdmin")) return true;
        var memberId = context.GetMemberId();
        if (memberId is null) return false;
        if (!await db.GroupAdmins.AnyAsync(a => a.GroupId == groupId && a.MemberId == memberId, ct)) return false;

        var member = await db.Users.FirstOrDefaultAsync(u => u.Id == memberId, ct);
        return member is { IsPaidTier: true };
    }
}
