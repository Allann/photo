using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using photo.Domain.Features.Identity;
using photo.Infrastructure.Data;
using photo.Infrastructure.Features.Identity;

namespace photo.Api.Features.Identity;

/// <summary><c>SiteAdmin:BootstrapEmail</c>: the Member who becomes the first Site Admin of an empty platform.</summary>
public sealed class SiteAdminOptions
{
    public const string Section = "SiteAdmin";
    public string? BootstrapEmail { get; set; }
}

public sealed record SiteAdminResponse(Guid Id, string Alias, string Email);

/// <summary>
/// Makes the configured Member the first Site Admin, once: only while nobody holds the role. Runs at startup and
/// when that email registers, so a fresh platform needs no trip to the Keycloak console.
/// </summary>
public sealed class SiteAdminBootstrap(
    IKeycloakAdminService keycloak, IOptions<SiteAdminOptions> options, ILogger<SiteAdminBootstrap> log)
{
    public const string Role = "SiteAdmin";

    /// <summary>At startup: the bootstrap Member, if they have registered.</summary>
    public async Task TryAsync(PhotoDbContext db, CancellationToken ct)
    {
        if (Email is not { } email) return;
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user is not null) await TryAsync(user, ct);
    }

    /// <summary>Grants the role when <paramref name="user"/> is the bootstrap Member and there is no Site Admin yet.</summary>
    public async Task TryAsync(AppUser user, CancellationToken ct)
    {
        if (Email is not { } email || user is not ActiveMember
            || !string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            if ((await keycloak.UsersInRealmRoleAsync(Role, ct)).Count > 0) return;
            await keycloak.AssignRealmRoleAsync(user.Id, Role, ct);
            log.LogInformation("Made {Email} the first Site Admin", email);
        }
        catch (HttpRequestException ex)
        {
            // Never block registration or startup on it; the next startup tries again.
            log.LogWarning(ex, "Could not bootstrap the Site Admin");
        }
    }

    private string? Email => string.IsNullOrWhiteSpace(options.Value.BootstrapEmail) ? null : options.Value.BootstrapEmail.Trim();
}

internal sealed class SiteAdminBootstrapWorker(IServiceScopeFactory scopes) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PhotoDbContext>();
        try { await scope.ServiceProvider.GetRequiredService<SiteAdminBootstrap>().TryAsync(db, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            scope.ServiceProvider.GetRequiredService<ILogger<SiteAdminBootstrapWorker>>().LogWarning(ex, "Site Admin bootstrap skipped");
        }
    }
}

/// <summary>The Site Admin grants and revokes the Site Admin role itself; the platform always keeps at least one.</summary>
public static class SiteAdminEndpoints
{
    public static IEndpointRouteBuilder MapSiteAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var admins = app.MapGroup("/admin/site-admins").RequireAuthorization(p => p.RequireRole(SiteAdminBootstrap.Role));
        admins.MapGet("/", List);
        admins.MapPut("/{memberId:guid}", Grant);
        admins.MapDelete("/{memberId:guid}", Revoke);
        return app;
    }

    private static async Task<IResult> List(IKeycloakAdminService keycloak, PhotoDbContext db, CancellationToken ct)
    {
        var ids = await keycloak.UsersInRealmRoleAsync(SiteAdminBootstrap.Role, ct);
        var users = await db.Users.Where(u => ids.Contains(u.Id)).ToListAsync(ct);
        return Results.Ok(users.Select(u => new SiteAdminResponse(u.Id.Id, u.DisplayName.Value, u.Email)).OrderBy(a => a.Alias).ToList());
    }

    /// <summary>The new Site Admin sees the console after their next sign-in (a new access token).</summary>
    private static async Task<IResult> Grant(Guid memberId, IKeycloakAdminService keycloak, PhotoDbContext db, CancellationToken ct)
    {
        var id = new MemberId(memberId);
        if (await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct) is not ActiveMember) return Results.NotFound();
        await keycloak.AssignRealmRoleAsync(id, SiteAdminBootstrap.Role, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> Revoke(Guid memberId, IKeycloakAdminService keycloak, CancellationToken ct)
    {
        var id = new MemberId(memberId);
        var admins = await keycloak.UsersInRealmRoleAsync(SiteAdminBootstrap.Role, ct);
        if (!admins.Contains(id)) return Results.NotFound();
        if (admins.Count == 1) return Results.Conflict("The last Site Admin cannot be removed.");
        await keycloak.RemoveRealmRoleAsync(id, SiteAdminBootstrap.Role, ct);
        return Results.NoContent();
    }
}
