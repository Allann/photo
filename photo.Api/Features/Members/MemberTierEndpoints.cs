using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Auth;
using photo.Api.Features.Groups;
using photo.Api.Features.Shared;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Infrastructure.Data;

namespace photo.Api.Features.Members;

/// <summary>A Member as the Site Admin sees them when managing the Paid Tier.</summary>
public sealed record AdminMemberResponse(Guid Id, string Alias, string Email, string Tier, DateTime? PaidTierSince, DateTime? PaidTierRequestedAt);

/// <summary>
/// Until billing exists (ADR-0005 as amended), the Site Admin grants and removes the Paid Tier by hand.
/// </summary>
public static class MemberTierEndpoints
{
    public static IEndpointRouteBuilder MapMemberTierEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/admin/members/{id:guid}/paid-tier")
            .RequireAuthorization(p => p.RequireRole("SiteAdmin"));

        group.MapPut("/", Grant);
        group.MapDelete("/", Remove);

        app.MapGet("/admin/members", Search).RequireAuthorization(p => p.RequireRole("SiteAdmin"));
        app.MapPost("/members/me/paid-tier-request", Request).RequireAuthorization();

        return app;
    }

    /// <summary>A Free Tier Member asks the Site Admin for the Paid Tier; asking twice is harmless.</summary>
    private static async Task<IResult> Request(HttpContext context, PhotoDbContext db, CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == memberId, ct);
        if (user is not ActiveMember) return Results.NotFound();

        try { user.RequestPaidTier(new UtcTimestamp(DateTime.UtcNow)); }
        catch (InvalidOperationException ex) { return Results.Conflict(ex.Message); }
        await db.SaveChangesAsync(ct);
        return Results.Ok(AuthEndpoints.ToResponse(user));
    }

    /// <summary>
    /// The Site Admin finds Members by alias or email to grant or remove the Paid Tier. Open Paid Tier requests
    /// come first, oldest first; <paramref name="requested"/> lists only those.
    /// </summary>
    private static async Task<IResult> Search(string? search, bool? requested, PhotoDbContext db, CancellationToken ct)
    {
        IQueryable<AppUser> members = db.Users;
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim().Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_")}%";
            members = db.Users.FromSql($"SELECT * FROM app_user WHERE display_name ILIKE {pattern} OR email ILIKE {pattern}");
        }
        members = members.Where(u => u is ActiveMember);
        if (requested == true) members = members.Where(u => EF.Property<DateTime?>(u, "_paidTierRequestedAt") != null);

        var found = await members
            .OrderBy(u => EF.Property<DateTime?>(u, "_paidTierRequestedAt") == null)
            .ThenBy(u => EF.Property<DateTime?>(u, "_paidTierRequestedAt"))
            .ThenBy(u => u.Email)
            .Take(50)
            .ToListAsync(ct);

        return Results.Ok(found.Select(u => new AdminMemberResponse(
            u.Id.Id, u.DisplayName.Value, u.Email, u.Tier.Name,
            (u.Tier as PaidTier)?.Since.Value, (u.Tier as FreeTier)?.PaidTierRequestedAt?.Value)).ToList());
    }

    private static Task<IResult> Grant(Guid id, PhotoDbContext db, CancellationToken ct) =>
        Change(id, db, (user, now) => user.GrantPaidTier(now), ct);

    /// <summary>Group Admin appointments end at once (ADR-0010); the gallery gets its 30-day grace.</summary>
    private static Task<IResult> Remove(Guid id, PhotoDbContext db, CancellationToken ct) =>
        Change(id, db, (user, now) => user.RemovePaidTier(now), ct,
            (user, now) => GroupAdminEndpoints.LapseAppointmentsAsync(db, user.Id, now, ct));

    private static async Task<IResult> Change(
        Guid id,
        PhotoDbContext db,
        Action<AppUser, UtcTimestamp> change,
        CancellationToken ct,
        Func<AppUser, UtcTimestamp, Task>? alsoDo = null)
    {
        var memberId = new MemberId(id);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == memberId, ct);
        if (user is null) return Results.NotFound();

        var now = new UtcTimestamp(DateTime.UtcNow);
        change(user, now);
        if (alsoDo is not null) await alsoDo(user, now);
        await db.SaveChangesAsync(ct);

        return Results.Ok(AuthEndpoints.ToResponse(user));
    }
}
