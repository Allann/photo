using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using photo.Api.Features.Auth;
using Xunit;

namespace photo.Tests.Fixtures;

internal sealed record TestMember(Guid Id, string Alias, string Token)
{
    public HttpClient Client(PhotoApiFactory factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        return client;
    }
}

internal static class TestMembers
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static Task<TestMember> MemberAsync(this PhotoApiFactory factory) => RegisterAsync(factory, null);

    public static Task<TestMember> SiteAdminAsync(this PhotoApiFactory factory) =>
        RegisterAsync(factory, factory.AssignSiteAdminRoleAsync);

    public static Task<TestMember> GroupAdminAsync(this PhotoApiFactory factory) =>
        RegisterAsync(factory, factory.AssignGroupAdminRoleAsync);

    private static async Task<TestMember> RegisterAsync(PhotoApiFactory factory, Func<Guid, Task>? assignRole)
    {
        var client = factory.CreateClient();
        var email = $"m-{Guid.NewGuid():N}@example.com";
        var alias = $"M{Guid.NewGuid():N}"[..20];

        var reg = await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, alias, "P@ssword1!"));
        Assert.True(reg.IsSuccessStatusCode, $"Register failed [{reg.StatusCode}]: {await reg.Content.ReadAsStringAsync()}");
        var profile = (await reg.Content.ReadFromJsonAsync<MemberProfileResponse>())!;

        if (assignRole is not null) await assignRole(profile.Id);

        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "P@ssword1!"));
        Assert.True(login.IsSuccessStatusCode, $"Login failed [{login.StatusCode}]");
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>(Json))!;

        return new TestMember(profile.Id, alias, token.AccessToken);
    }
}
