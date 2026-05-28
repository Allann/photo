using photo.Domain.Features.Identity;

namespace photo.Infrastructure.Features.Identity;

public interface IKeycloakAdminService
{
    Task<MemberId> CreateUserAsync(string email, string alias, string password, CancellationToken ct = default);
}
