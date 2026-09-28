using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using photo.Api.Features.Auth;
using photo.Api.Features.Members;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Members;

[Collection(PhotoApiCollection.Name)]
public class ProfileTests(PhotoApiFactory factory)
{
    private async Task<(string Token, Guid MemberId)> RegisterAndLoginAsync(HttpClient client)
    {
        var email = $"profile-{Guid.NewGuid():N}@example.com";
        var alias = $"PA{Guid.NewGuid():N}"[..20];

        var reg = await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, alias, "P@ssword1!"));
        var regBody = await reg.Content.ReadAsStringAsync();
        Assert.True(reg.IsSuccessStatusCode, $"Register failed [{reg.StatusCode}]: {regBody}");
        var profile = await reg.Content.ReadFromJsonAsync<MemberProfileResponse>();

        var loginResp = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "P@ssword1!"));
        var loginBody = await loginResp.Content.ReadAsStringAsync();
        Assert.True(loginResp.IsSuccessStatusCode, $"Login failed [{loginResp.StatusCode}]: {loginBody}");
        var token = System.Text.Json.JsonSerializer.Deserialize<TokenResponse>(loginBody,
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

        return (token.AccessToken, profile!.Id);
    }

    [Fact]
    public async Task GetMe_WithValidToken_Returns200WithProfile()
    {
        var client = factory.CreateClient();
        var (token, _) = await RegisterAndLoginAsync(client);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync("/members/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<MemberProfileResponse>();
        Assert.NotNull(body);
        Assert.NotEqual(Guid.Empty, body.Id);
    }

    [Fact]
    public async Task GetMe_WithoutToken_Returns401()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/members/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task PatchMe_UpdatesAliasAndEditingSoftware()
    {
        var client = factory.CreateClient();
        var (token, _) = await RegisterAndLoginAsync(client);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.PatchAsJsonAsync("/members/me",
            new UpdateProfileRequest("UpdatedAlias", "Lightroom"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<MemberProfileResponse>();
        Assert.NotNull(body);
        Assert.Equal("UpdatedAlias", body.Alias);
        Assert.Equal("Lightroom", body.EditingSoftwarePreference);
    }

    [Fact]
    public async Task DeleteMe_DeletesTheAccount_Returns204()
    {
        var client = factory.CreateClient();
        var (token, _) = await RegisterAndLoginAsync(client);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.DeleteAsync("/members/me");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }
}
