using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Auth;
using photo.Api.Features.Shared;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Infrastructure.Data;
using photo.Infrastructure.Features.Identity;
using photo.Infrastructure.Features.ImageIngest;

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
        var memberId = context.GetMemberId();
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
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var user = await db.Set<ActiveMember>().FirstOrDefaultAsync(u => u.Id == memberId, ct);
        if (user is null) return Results.NotFound();

        Alias alias;
        try { alias = new Alias(request.Alias ?? user.DisplayName.Value); }
        catch (ArgumentException) { return Results.BadRequest("Invalid alias."); }
        if (string.Equals(alias.Value, DeletedMember.ShownAs, StringComparison.OrdinalIgnoreCase))
            return Results.BadRequest("That alias is reserved.");

        user.UpdateProfile(alias, request.EditingSoftwarePreference);
        await db.SaveChangesAsync(ct);

        return Results.Ok(AuthEndpoints.ToResponse(user));
    }

    /// <summary>
    /// Deletes the caller's account (see <see cref="AccountDeletion"/>). <c>?keepPosts=true</c> keeps their Posts,
    /// anonymised. Afterwards their tokens are rejected.
    /// </summary>
    private static async Task<IResult> DeleteMe(
        bool? keepPosts,
        HttpContext context,
        PhotoDbContext db,
        IBlobStorageService blobs,
        IKeycloakAdminService keycloak,
        ILoggerFactory logs,
        CancellationToken ct)
    {
        var memberId = context.GetMemberId();
        if (memberId is null) return Results.Unauthorized();

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == memberId, ct);
        if (user is null or DeletedMember) return Results.NotFound();

        await AccountDeletion.DeleteAsync(db, blobs, keycloak, logs.CreateLogger(nameof(AccountDeletion)), user, keepPosts == true, ct);
        return Results.NoContent();
    }

}
