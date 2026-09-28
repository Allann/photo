using Microsoft.EntityFrameworkCore;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Works;
using photo.Infrastructure.Data;
using photo.Infrastructure.Features.Identity;

namespace photo.Api.Features.Auth;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/auth");

        group.MapPost("/register", Register);
        group.MapPost("/login", Login);

        return app;
    }

    private static async Task<IResult> Register(
        RegisterRequest request,
        IKeycloakAdminService keycloak,
        PhotoDbContext db,
        CancellationToken ct)
    {
        Alias alias;
        try { alias = new Alias(request.Alias); }
        catch (ArgumentException) { return Results.BadRequest("Invalid alias."); }
        if (string.Equals(alias.Value, DeletedMember.ShownAs, StringComparison.OrdinalIgnoreCase))
            return Results.BadRequest("That alias is reserved.");

        var aliasExists = await db.Users.AnyAsync(
            u => u.DisplayName == alias, ct);

        if (aliasExists)
            return Results.Conflict("Alias is already taken.");

        MemberId memberId;
        try
        {
            memberId = await keycloak.CreateUserAsync(request.Email, request.Alias, request.Password, ct);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is System.Net.HttpStatusCode.Conflict)
        {
            return Results.Conflict("Email is already registered.");
        }

        var user = AppUser.Register(
            memberId,
            request.Email,
            alias,
            new UtcTimestamp(DateTime.UtcNow));

        db.Users.Add(user);
        await db.SaveChangesAsync(ct);

        return Results.Created($"/members/{user.Id.Id}", ToResponse(user));
    }

    private static async Task<IResult> Login(
        LoginRequest request,
        IKeycloakTokenService tokenService,
        CancellationToken ct)
    {
        var token = await tokenService.GetAccessTokenAsync(request.Email, request.Password, ct);

        if (token is null)
            return Results.Unauthorized();

        return Results.Ok(new TokenResponse(token));
    }

    internal static MemberProfileResponse ToResponse(AppUser user) =>
        new(user.Id.Id, user.Email, user.DisplayName.Value, user.EditingSoftwarePreference,
            user.Tier.Name,
            (user.Tier as PaidTier)?.Since.Value,
            (user.Tier as FreeTier)?.PaidTierEndedAt?.Value,
            ExhibitLimit.For(user.Tier));
}
