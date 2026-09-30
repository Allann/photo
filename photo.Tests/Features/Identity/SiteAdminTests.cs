using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using photo.Api.Features.Auth;
using photo.Api.Features.Identity;
using photo.Domain.Features.Identity;
using photo.Domain.Features.Shared;
using photo.Infrastructure.Features.Identity;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Identity;

/// <summary>Only the role calls matter here; the rest of Keycloak is out of scope.</summary>
internal sealed class FakeKeycloakRoles(params MemberId[] siteAdmins) : IKeycloakAdminService
{
    public readonly HashSet<MemberId> SiteAdmins = [.. siteAdmins];
    public bool Unreachable;

    public Task AssignRealmRoleAsync(MemberId id, string roleName, CancellationToken ct = default)
    {
        if (Unreachable) throw new HttpRequestException("Keycloak is down");
        SiteAdmins.Add(id);
        return Task.CompletedTask;
    }

    public Task RemoveRealmRoleAsync(MemberId id, string roleName, CancellationToken ct = default)
    {
        SiteAdmins.Remove(id);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<MemberId>> UsersInRealmRoleAsync(string roleName, CancellationToken ct = default) =>
        Unreachable ? throw new HttpRequestException("Keycloak is down") : Task.FromResult<IReadOnlyList<MemberId>>(SiteAdmins.ToList());

    public Task<MemberId> CreateUserAsync(string email, string alias, string password, CancellationToken ct = default) => throw new NotSupportedException();
    public Task DeleteUserAsync(MemberId id, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<MemberId?> FindUserByEmailAsync(string email, CancellationToken ct = default) => throw new NotSupportedException();
    public Task EnsureDesktopClientAsync(CancellationToken ct = default) => throw new NotSupportedException();
}

public class SiteAdminBootstrapTests
{
    private static readonly UtcTimestamp Now = new(new DateTime(2026, 9, 30, 0, 0, 0, DateTimeKind.Utc));

    private static ActiveMember Member(string email) => AppUser.Register(new MemberId(Guid.NewGuid()), email, new Alias("Founder"), Now);

    private static SiteAdminBootstrap Bootstrap(FakeKeycloakRoles keycloak, string? email) =>
        new(keycloak, Options.Create(new SiteAdminOptions { BootstrapEmail = email }), NullLogger<SiteAdminBootstrap>.Instance);

    [Fact]
    public async Task The_configured_Member_becomes_the_first_Site_Admin()
    {
        var keycloak = new FakeKeycloakRoles();
        var founder = Member("founder@talovyn.test");

        await Bootstrap(keycloak, " Founder@Talovyn.test ").TryAsync(founder, CancellationToken.None);

        Assert.Equal([founder.Id], keycloak.SiteAdmins);
    }

    [Fact]
    public async Task Nothing_happens_once_there_is_a_Site_Admin_or_for_anyone_else_or_without_configuration()
    {
        var existing = new MemberId(Guid.NewGuid());
        var keycloak = new FakeKeycloakRoles(existing);
        var founder = Member("founder@talovyn.test");

        await Bootstrap(keycloak, "founder@talovyn.test").TryAsync(founder, CancellationToken.None);
        Assert.Equal([existing], keycloak.SiteAdmins);

        var empty = new FakeKeycloakRoles();
        await Bootstrap(empty, "founder@talovyn.test").TryAsync(Member("someone@talovyn.test"), CancellationToken.None);
        await Bootstrap(empty, null).TryAsync(founder, CancellationToken.None);
        Assert.Empty(empty.SiteAdmins);
    }

    [Fact]
    public async Task Keycloak_being_unreachable_never_breaks_registration()
    {
        var keycloak = new FakeKeycloakRoles { Unreachable = true };

        await Bootstrap(keycloak, "founder@talovyn.test").TryAsync(Member("founder@talovyn.test"), CancellationToken.None);

        Assert.Empty(keycloak.SiteAdmins);
    }
}

[Collection(PhotoApiCollection.Name)]
public class SiteAdminEndpointTests(PhotoApiFactory factory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private async Task<(Guid Id, string Email)> RegisterAsync()
    {
        var email = $"sa-{Guid.NewGuid():N}@example.com";
        var reg = await factory.CreateClient().PostAsJsonAsync("/auth/register", new RegisterRequest(email, $"S{Guid.NewGuid():N}"[..20], "P@ssword1!"));
        return ((await reg.Content.ReadFromJsonAsync<MemberProfileResponse>())!.Id, email);
    }

    private async Task<HttpClient> SignInAsync(string email)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "P@ssword1!"));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>(Json))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        return client;
    }

    [Fact]
    public async Task SiteAdmin_GrantsTheRole_WhichWorksFromTheNextSignIn_ThenRevokesIt()
    {
        var siteAdmin = (await factory.SiteAdminAsync()).Client(factory);
        var (id, email) = await RegisterAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await (await SignInAsync(email)).GetAsync("/admin/groups")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await siteAdmin.PutAsync($"/admin/site-admins/{id}", null)).StatusCode);

        Assert.Contains((await siteAdmin.GetFromJsonAsync<List<SiteAdminResponse>>("/admin/site-admins"))!, a => a.Id == id && a.Email == email);
        Assert.Equal(HttpStatusCode.OK, (await (await SignInAsync(email)).GetAsync("/admin/groups")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await siteAdmin.DeleteAsync($"/admin/site-admins/{id}")).StatusCode);
        Assert.DoesNotContain((await siteAdmin.GetFromJsonAsync<List<SiteAdminResponse>>("/admin/site-admins"))!, a => a.Id == id);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await SignInAsync(email)).GetAsync("/admin/groups")).StatusCode);
    }

    [Fact]
    public async Task Granting_an_unknown_Member_or_revoking_a_non_admin_is_404()
    {
        var siteAdmin = (await factory.SiteAdminAsync()).Client(factory);
        var (id, _) = await RegisterAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await siteAdmin.PutAsync($"/admin/site-admins/{Guid.NewGuid()}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await siteAdmin.DeleteAsync($"/admin/site-admins/{id}")).StatusCode);
    }

    [Fact]
    public async Task Members_cannot_manage_Site_Admins()
    {
        var member = (await factory.MemberAsync()).Client(factory);

        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/admin/site-admins")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PutAsync($"/admin/site-admins/{Guid.NewGuid()}", null)).StatusCode);
    }

    [Fact]
    public async Task The_last_Site_Admin_cannot_be_revoked()
    {
        var admin = await factory.SiteAdminAsync();
        var onlyOne = new FakeKeycloakRoles(new MemberId(admin.Id));
        using var app = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IKeycloakAdminService>(onlyOne)));
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin.Token);

        var response = await client.DeleteAsync($"/admin/site-admins/{admin.Id}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains(new MemberId(admin.Id), onlyOne.SiteAdmins);
    }
}
