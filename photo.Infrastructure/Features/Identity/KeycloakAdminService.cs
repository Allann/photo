using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using photo.Domain.Features.Identity;

namespace photo.Infrastructure.Features.Identity;

public sealed class KeycloakAdminService(
    HttpClient http,
    IOptions<KeycloakAdminOptions> options) : IKeycloakAdminService
{
    private readonly KeycloakAdminOptions _opts = options.Value;

    public async Task<MemberId> CreateUserAsync(
        string email, string alias, string password, CancellationToken ct = default)
    {
        var token = await GetAdminTokenAsync(ct);

        var userId = await CreateKeycloakUserAsync(token, email, alias, password, ct);
        await AssignRealmRoleAsync(token, userId, "Member", ct);

        return new MemberId(userId);
    }

    public async Task DeleteUserAsync(MemberId id, CancellationToken ct = default)
    {
        var token = await GetAdminTokenAsync(ct);
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{_opts.BaseUrl}/admin/realms/{_opts.Realm}/users/{id.Id}");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        var response = await http.SendAsync(request, ct);
        if (response.StatusCode != System.Net.HttpStatusCode.NotFound) response.EnsureSuccessStatusCode();
    }

    public async Task<MemberId?> FindUserByEmailAsync(string email, CancellationToken ct = default)
    {
        var token = await GetAdminTokenAsync(ct);
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"{_opts.BaseUrl}/admin/realms/{_opts.Realm}/users?email={Uri.EscapeDataString(email)}&exact=true");
        request.Headers.Authorization = new("Bearer", token);

        var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        var users = await response.Content.ReadFromJsonAsync<JsonElement[]>(ct) ?? [];
        return users.Length == 0 ? null : new MemberId(Guid.Parse(users[0].GetProperty("id").GetString()!));
    }

    public async Task AssignRealmRoleAsync(MemberId id, string roleName, CancellationToken ct = default)
    {
        var token = await GetAdminTokenAsync(ct);
        await AssignRealmRoleAsync(token, id.Id, roleName, ct);
    }

    public async Task RemoveRealmRoleAsync(MemberId id, string roleName, CancellationToken ct = default)
    {
        var token = await GetAdminTokenAsync(ct);
        var role = await GetRealmRoleAsync(token, roleName, ct);

        using var request = new HttpRequestMessage(HttpMethod.Delete,
            $"{_opts.BaseUrl}/admin/realms/{_opts.Realm}/users/{id.Id}/role-mappings/realm");
        request.Headers.Authorization = new("Bearer", token);
        request.Content = JsonContent.Create(new[] { role });

        var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }

    public async Task<IReadOnlyList<MemberId>> UsersInRealmRoleAsync(string roleName, CancellationToken ct = default)
    {
        var token = await GetAdminTokenAsync(ct);
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"{_opts.BaseUrl}/admin/realms/{_opts.Realm}/roles/{roleName}/users?max=1000");
        request.Headers.Authorization = new("Bearer", token);

        var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        var users = await response.Content.ReadFromJsonAsync<JsonElement[]>(ct) ?? [];
        return users.Select(u => new MemberId(Guid.Parse(u.GetProperty("id").GetString()!))).ToList();
    }

    public const string DesktopClientId = "photo-desktop";

    /// <summary>Keep in sync with the photo-desktop client in photo.AppHost/Realms/photo-realm.json.</summary>
    private static object DesktopClient => new
    {
        clientId = DesktopClientId,
        name = "Talovyn Desktop",
        enabled = true,
        protocol = "openid-connect",
        publicClient = true,
        standardFlowEnabled = true,
        implicitFlowEnabled = false,
        directAccessGrantsEnabled = false,
        redirectUris = new[] { "http://127.0.0.1/*" },
        attributes = new Dictionary<string, string>
        {
            ["pkce.code.challenge.method"] = "S256",
            ["post.logout.redirect.uris"] = "http://127.0.0.1/*",
        },
    };

    public async Task EnsureDesktopClientAsync(CancellationToken ct = default)
    {
        var token = await GetAdminTokenAsync(ct);
        using var find = new HttpRequestMessage(HttpMethod.Get,
            $"{_opts.BaseUrl}/admin/realms/{_opts.Realm}/clients?clientId={DesktopClientId}");
        find.Headers.Authorization = new("Bearer", token);
        var found = await http.SendAsync(find, ct);
        found.EnsureSuccessStatusCode();
        if ((await found.Content.ReadFromJsonAsync<JsonElement[]>(ct) ?? []).Length > 0) return;

        using var create = new HttpRequestMessage(HttpMethod.Post, $"{_opts.BaseUrl}/admin/realms/{_opts.Realm}/clients");
        create.Headers.Authorization = new("Bearer", token);
        create.Content = JsonContent.Create(DesktopClient);
        var created = await http.SendAsync(create, ct);
        if (created.StatusCode != System.Net.HttpStatusCode.Conflict) created.EnsureSuccessStatusCode();
    }

    private async Task<string> GetAdminTokenAsync(CancellationToken ct)
    {
        var response = await http.PostAsync(
            $"{_opts.BaseUrl}/realms/master/protocol/openid-connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "password",
                ["client_id"] = "admin-cli",
                ["username"] = _opts.AdminUsername,
                ["password"] = _opts.AdminPassword,
            }),
            ct);

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        return body.GetProperty("access_token").GetString()!;
    }

    private async Task<Guid> CreateKeycloakUserAsync(
        string token, string email, string alias, string password, CancellationToken ct)
    {
        using var createRequest = new HttpRequestMessage(
            HttpMethod.Post,
            $"{_opts.BaseUrl}/admin/realms/{_opts.Realm}/users");

        createRequest.Headers.Authorization = new("Bearer", token);
        createRequest.Content = JsonContent.Create(new
        {
            username = email,
            email,
            firstName = alias,
            enabled = true,
            emailVerified = true,
        });

        var createResponse = await http.SendAsync(createRequest, ct);
        createResponse.EnsureSuccessStatusCode();

        var location = createResponse.Headers.Location!.ToString();
        var userId = Guid.Parse(location.Split('/').Last());

        // Set password (non-temporary, separate call avoids embedded-credentials issues in some KC versions)
        await SetPasswordAsync(token, userId, password, ct);

        // Explicitly clear any realm-default required actions
        await ClearRequiredActionsAsync(token, userId, ct);

        return userId;
    }

    private async Task SetPasswordAsync(string token, Guid userId, string password, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Put,
            $"{_opts.BaseUrl}/admin/realms/{_opts.Realm}/users/{userId}/reset-password");

        request.Headers.Authorization = new("Bearer", token);
        request.Content = JsonContent.Create(new { type = "password", value = password, temporary = false });

        var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }

    private async Task ClearRequiredActionsAsync(string token, Guid userId, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Put,
            $"{_opts.BaseUrl}/admin/realms/{_opts.Realm}/users/{userId}");

        request.Headers.Authorization = new("Bearer", token);
        request.Content = JsonContent.Create(new { requiredActions = Array.Empty<string>() });

        var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }

    private async Task AssignRealmRoleAsync(
        string token, Guid userId, string roleName, CancellationToken ct)
    {
        var role = await GetRealmRoleAsync(token, roleName, ct);

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"{_opts.BaseUrl}/admin/realms/{_opts.Realm}/users/{userId}/role-mappings/realm");

        request.Headers.Authorization = new("Bearer", token);
        request.Content = JsonContent.Create(new[] { role });

        var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }

    private async Task<JsonElement> GetRealmRoleAsync(string token, string roleName, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"{_opts.BaseUrl}/admin/realms/{_opts.Realm}/roles/{roleName}");

        request.Headers.Authorization = new("Bearer", token);

        var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }
}
