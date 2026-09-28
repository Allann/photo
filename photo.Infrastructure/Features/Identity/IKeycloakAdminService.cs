using photo.Domain.Features.Identity;

namespace photo.Infrastructure.Features.Identity;

public interface IKeycloakAdminService
{
    Task<MemberId> CreateUserAsync(string email, string alias, string password, CancellationToken ct = default);

    /// <summary>Deletes the Keycloak user, ending their sessions. A user already gone is not an error.</summary>
    Task DeleteUserAsync(MemberId id, CancellationToken ct = default);
}
