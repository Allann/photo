using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;

namespace photo.Api.Features.Identity;

public sealed class KeycloakRolesClaimsTransformation : IClaimsTransformation
{
    public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        var realmAccessClaim = principal.FindFirst("realm_access")?.Value;
        if (realmAccessClaim is null) return Task.FromResult(principal);

        using var doc = JsonDocument.Parse(realmAccessClaim);
        if (!doc.RootElement.TryGetProperty("roles", out var roles))
            return Task.FromResult(principal);

        var identity = new ClaimsIdentity();
        foreach (var role in roles.EnumerateArray())
        {
            var roleName = role.GetString();
            if (roleName is not null)
                identity.AddClaim(new Claim(ClaimTypes.Role, roleName));
        }

        principal.AddIdentity(identity);
        return Task.FromResult(principal);
    }
}
