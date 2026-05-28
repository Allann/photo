using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace photo.Infrastructure.Features.Identity;

public sealed class KeycloakTokenService(
    HttpClient http,
    IConfiguration configuration) : IKeycloakTokenService
{
    public async Task<string?> GetAccessTokenAsync(
        string email, string password, CancellationToken ct = default)
    {
        var baseUrl = configuration["Keycloak:auth-server-url"]!.TrimEnd('/');
        var realm = configuration["Keycloak:realm"]!;
        var clientId = configuration["Keycloak:resource"]!;

        var response = await http.PostAsync(
            $"{baseUrl}/realms/{realm}/protocol/openid-connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "password",
                ["client_id"] = clientId,
                ["username"] = email,
                ["password"] = password,
            }),
            ct);

        if (!response.IsSuccessStatusCode)
            return null;

        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        return body.GetProperty("access_token").GetString();
    }
}
