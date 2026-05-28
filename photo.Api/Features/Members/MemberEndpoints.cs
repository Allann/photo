using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Auth;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Infrastructure.Data;

namespace photo.Api.Features.Members;

public static class MemberEndpoints
{
    public static IEndpointRouteBuilder MapMemberEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/members").RequireAuthorization();

        group.MapGet("/me", GetMe);
        group.MapMethods("/me", ["PATCH"], PatchMe);
        group.MapDelete("/me", DeleteMe);

        return app;
    }

    private static async Task<IResult> GetMe(
        HttpContext context,
        PhotoDbContext db,
        CancellationToken ct)
    {
        var memberId = GetMemberIdFromClaims(context);
        if (memberId is null) return Results.Unauthorized();

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == memberId, ct);
        if (user is null) return Results.NotFound();

        return Results.Ok(AuthEndpoints.ToResponse(user));
    }

    private static async Task<IResult> PatchMe(
        UpdateProfileRequest request,
        HttpContext context,
        PhotoDbContext db,
        CancellationToken ct)
    {
        var memberId = GetMemberIdFromClaims(context);
        if (memberId is null) return Results.Unauthorized();

        var user = await db.Set<ActiveMember>().FirstOrDefaultAsync(u => u.Id == memberId, ct);
        if (user is null) return Results.NotFound();

        Alias alias;
        try { alias = new Alias(request.Alias ?? user.DisplayName.Value); }
        catch (ArgumentException) { return Results.BadRequest("Invalid alias."); }

        user.UpdateProfile(alias, request.EditingSoftwarePreference);
        await db.SaveChangesAsync(ct);

        return Results.Ok(AuthEndpoints.ToResponse(user));
    }

    private static async Task<IResult> DeleteMe(
        HttpContext context,
        PhotoDbContext db,
        CancellationToken ct)
    {
        var memberId = GetMemberIdFromClaims(context);
        if (memberId is null) return Results.Unauthorized();

        var affected = await db.Set<ActiveMember>()
            .Where(u => u.Id == memberId)
            .ExecuteUpdateAsync(s => s.SetProperty(
                u => EF.Property<string>(u, "account_status"), "PendingDeletion"), ct);

        return affected == 0 ? Results.NotFound() : Results.Accepted();
    }

    private static MemberId? GetMemberIdFromClaims(HttpContext context)
    {
        var sub = context.User.FindFirst("sub")?.Value
                  ?? context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (sub is null || !Guid.TryParse(sub, out var guid))
            return null;

        return new MemberId(guid);
    }
}
