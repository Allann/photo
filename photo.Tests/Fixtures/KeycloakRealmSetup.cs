using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace photo.Tests.Fixtures;

internal sealed class KeycloakRealmSetup(string baseUrl)
{
    public const string Realm = "photo";
    public const string FrontendClientId = "photo-frontend";

    public async Task RunAsync()
    {
        using var http = new HttpClient();

        var token = await GetAdminTokenAsync(http);
        await CreateRealmAsync(http, token);
        await DisableDefaultRequiredActionsAsync(http, token);
        await CreateFrontendClientAsync(http, token);
        await CreateRolesAsync(http, token);
    }

    private async Task<string> GetAdminTokenAsync(HttpClient http)
    {
        var response = await http.PostAsync(
            $"{baseUrl}/realms/master/protocol/openid-connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "password",
                ["client_id"] = "admin-cli",
                ["username"] = "admin",
                ["password"] = "admin",
            }));

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("access_token").GetString()!;
    }

    private async Task CreateRealmAsync(HttpClient http, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/admin/realms");
        request.Headers.Authorization = new("Bearer", token);
        request.Content = JsonContent.Create(new
        {
            realm = Realm,
            enabled = true,
            displayName = "Photo Platform",
        });

        var response = await http.SendAsync(request);
        if (response.StatusCode != HttpStatusCode.Conflict)
            response.EnsureSuccessStatusCode();
    }

    private async Task DisableDefaultRequiredActionsAsync(HttpClient http, string token)
    {
        // Fetch all required action definitions for the realm
        using var getRequest = new HttpRequestMessage(
            HttpMethod.Get,
            $"{baseUrl}/admin/realms/{Realm}/authentication/required-actions");
        getRequest.Headers.Authorization = new("Bearer", token);

        var getResponse = await http.SendAsync(getRequest);
        if (!getResponse.IsSuccessStatusCode) return;

        var actions = await getResponse.Content.ReadFromJsonAsync<JsonElement[]>() ?? [];

        foreach (var action in actions)
        {
            var alias = action.GetProperty("alias").GetString()!;
            var isDefault = action.TryGetProperty("defaultAction", out var dv) && dv.GetBoolean();
            if (!isDefault) continue;

            // PUT to disable as default action
            using var putRequest = new HttpRequestMessage(
                HttpMethod.Put,
                $"{baseUrl}/admin/realms/{Realm}/authentication/required-actions/{Uri.EscapeDataString(alias)}");
            putRequest.Headers.Authorization = new("Bearer", token);
            putRequest.Content = JsonContent.Create(new { alias, defaultAction = false });

            await http.SendAsync(putRequest);
        }
    }

    private async Task CreateFrontendClientAsync(HttpClient http, string token)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"{baseUrl}/admin/realms/{Realm}/clients");

        request.Headers.Authorization = new("Bearer", token);
        request.Content = JsonContent.Create(new
        {
            clientId = FrontendClientId,
            publicClient = true,
            directAccessGrantsEnabled = true,
            enabled = true,
        });

        var response = await http.SendAsync(request);
        if (response.StatusCode != HttpStatusCode.Conflict)
            response.EnsureSuccessStatusCode();
    }

    private async Task CreateRolesAsync(HttpClient http, string token)
    {
        foreach (var role in new[] { "Member", "GroupAdmin", "SiteAdmin" })
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"{baseUrl}/admin/realms/{Realm}/roles");

            request.Headers.Authorization = new("Bearer", token);
            request.Content = JsonContent.Create(new { name = role });

            var response = await http.SendAsync(request);
            if (response.StatusCode != HttpStatusCode.Conflict)
                response.EnsureSuccessStatusCode();
        }
    }
}
