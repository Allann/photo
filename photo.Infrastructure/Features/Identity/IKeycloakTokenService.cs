namespace photo.Infrastructure.Features.Identity;

public interface IKeycloakTokenService
{
    Task<string?> GetAccessTokenAsync(string email, string password, CancellationToken ct = default);
}
