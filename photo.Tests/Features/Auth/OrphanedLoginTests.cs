using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using photo.Api.Features.Auth;
using photo.Api.Features.Identity;
using photo.Infrastructure.Features.Identity;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Auth;

/// <summary>
/// A Keycloak login with no Member profile behind it: registration half done, a database reset, or a login made in
/// Keycloak by hand. It can read, cannot write, and registering again with its own password restores the profile.
/// </summary>
[Collection(PhotoApiCollection.Name)]
public class OrphanedLoginTests(PhotoApiFactory factory)
{
    const string Password = "P@ssword1!";

    /// <summary>A Keycloak login only, as if the Member row had never been saved.</summary>
    private async Task<(string Email, Guid Id)> OrphanedLoginAsync()
    {
        var email = $"orphan-{Guid.NewGuid():N}@example.com";
        using var scope = factory.Services.CreateScope();
        var keycloak = scope.ServiceProvider.GetRequiredService<IKeycloakAdminService>();
        var id = await keycloak.CreateUserAsync(email, "Orphan", Password);
        return (email, id.Id);
    }

    private static RegisterRequest Registration(string email, string password = Password) =>
        new(email, $"R{Guid.NewGuid():N}"[..20], password);

    private async Task<HttpClient> SignedInAsync(string email)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, Password));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        return client;
    }

    [Fact]
    public async Task Writes_from_a_login_without_a_profile_are_refused_with_the_way_out_not_a_crash()
    {
        var (email, _) = await OrphanedLoginAsync();
        var client = await SignedInAsync(email);

        var share = await client.PostAsync("/works", TestImages.Form(TestImages.JpegWithExif()));

        Assert.Equal(HttpStatusCode.Forbidden, share.StatusCode);
        Assert.Equal(MemberProfileGate.Message, await share.Content.ReadFromJsonAsync<string>());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/works/mine")).StatusCode);
    }

    [Fact]
    public async Task Registering_again_with_the_same_password_restores_the_profile_on_the_existing_login()
    {
        var (email, id) = await OrphanedLoginAsync();
        var request = Registration(email);

        var response = await factory.CreateClient().PostAsJsonAsync("/auth/register", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var profile = await response.Content.ReadFromJsonAsync<MemberProfileResponse>();
        Assert.Equal((id, request.Alias), (profile!.Id, profile.Alias));

        var client = await SignedInAsync(email);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsync("/works", TestImages.Form(TestImages.JpegWithExif()))).StatusCode);
    }

    [Fact]
    public async Task A_wrong_password_cannot_claim_someone_else_s_login()
    {
        var (email, _) = await OrphanedLoginAsync();

        var response = await factory.CreateClient().PostAsJsonAsync("/auth/register", Registration(email, "Wr0ng-password!"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task An_email_that_already_has_a_profile_stays_taken()
    {
        var member = await factory.MemberAsync();
        var email = (await member.Client(factory).GetFromJsonAsync<MemberProfileResponse>("/members/me"))!.Email;

        var response = await factory.CreateClient().PostAsJsonAsync("/auth/register", Registration(email));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }
}
