using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Auth;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Infrastructure.Data;

namespace photo.Api.Features.Members;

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

        return app;
    }

    private static Task<IResult> Grant(Guid id, PhotoDbContext db, CancellationToken ct) =>
        Change(id, db, (user, now) => user.GrantPaidTier(now), ct);

    private static Task<IResult> Remove(Guid id, PhotoDbContext db, CancellationToken ct) =>
        Change(id, db, (user, now) => user.RemovePaidTier(now), ct);

    private static async Task<IResult> Change(
        Guid id,
        PhotoDbContext db,
        Action<AppUser, UtcTimestamp> change,
        CancellationToken ct)
    {
        var memberId = new MemberId(id);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == memberId, ct);
        if (user is null) return Results.NotFound();

        change(user, new UtcTimestamp(DateTime.UtcNow));
        await db.SaveChangesAsync(ct);

        return Results.Ok(AuthEndpoints.ToResponse(user));
    }
}
