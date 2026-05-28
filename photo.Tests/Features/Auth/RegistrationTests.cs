using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using photo.Api.Features.Auth;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Auth;

[Collection(PhotoApiCollection.Name)]
public class RegistrationTests(PhotoApiFactory factory)
{
    [Fact]
    public async Task Register_ValidRequest_Returns201WithProfile()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/auth/register", new RegisterRequest(
            "jane@example.com", "JanePhoto", "P@ssword1!"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<MemberProfileResponse>();
        Assert.NotNull(body);
        Assert.NotEqual(Guid.Empty, body.Id);
        Assert.Equal("jane@example.com", body.Email);
        Assert.Equal("JanePhoto", body.Alias);
    }

    [Fact]
    public async Task Register_DuplicateAlias_Returns409()
    {
        var client = factory.CreateClient();
        var email1 = $"user1-{Guid.NewGuid():N}@example.com";
        var email2 = $"user2-{Guid.NewGuid():N}@example.com";
        const string sharedAlias = "DuplicateAlias";

        await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email1, sharedAlias, "P@ssword1!"));

        var response = await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email2, sharedAlias, "P@ssword1!"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }
}
