using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.Auth;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Auth;

[Collection(PhotoApiCollection.Name)]
public class LoginTests(PhotoApiFactory factory)
{
    [Fact]
    public async Task Login_ValidCredentials_Returns200WithToken()
    {
        var client = factory.CreateClient();
        var email = $"login-{Guid.NewGuid():N}@example.com";

        await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, $"Alias{Guid.NewGuid():N}"[..20], "P@ssword1!"));

        var response = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "P@ssword1!"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(body);
        Assert.False(string.IsNullOrWhiteSpace(body.AccessToken));
    }

    [Fact]
    public async Task Login_WrongPassword_Returns401()
    {
        var client = factory.CreateClient();
        var email = $"badpw-{Guid.NewGuid():N}@example.com";

        await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, $"Alias{Guid.NewGuid():N}"[..20], "P@ssword1!"));

        var response = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "wrong-password"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
