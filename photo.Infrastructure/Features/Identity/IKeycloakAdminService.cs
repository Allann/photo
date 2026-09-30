using photo.Domain.Features.Identity;

namespace photo.Infrastructure.Features.Identity;

public interface IKeycloakAdminService
{
    Task<MemberId> CreateUserAsync(string email, string alias, string password, CancellationToken ct = default);

    /// <summary>Deletes the Keycloak user, ending their sessions. A user already gone is not an error.</summary>
    Task DeleteUserAsync(MemberId id, CancellationToken ct = default);

    /// <summary>The Keycloak user with exactly this email, or null.</summary>
    Task<MemberId?> FindUserByEmailAsync(string email, CancellationToken ct = default);

    /// <summary>Grants a realm role (Member, GroupAdmin, SiteAdmin). Granting a role the user already has is not an error.</summary>
    Task AssignRealmRoleAsync(MemberId id, string roleName, CancellationToken ct = default);

    /// <summary>Takes a realm role away. Removing a role the user does not have is not an error.</summary>
    Task RemoveRealmRoleAsync(MemberId id, string roleName, CancellationToken ct = default);

    /// <summary>Everyone holding the realm role directly.</summary>
    Task<IReadOnlyList<MemberId>> UsersInRealmRoleAsync(string roleName, CancellationToken ct = default);

    /// <summary>
    /// Creates the Talovyn Desktop public client when the realm lacks it. A realm import only applies to an empty
    /// Keycloak volume, so development realms created before the client existed get it this way.
    /// </summary>
    Task EnsureDesktopClientAsync(CancellationToken ct = default);
}
