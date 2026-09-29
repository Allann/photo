using System.Net;
using System.Text.Json;
using Photo.Desktop.Community;

namespace Photo.Desktop.Tests;

public sealed class CommunitySessionTests
{
    const string TokenPath = "/realms/photo/protocol/openid-connect/token";
    const string LogoutPath = "/realms/photo/protocol/openid-connect/logout";

    readonly FakeCommunity _community = new FakeCommunity()
        .IssuesTokens()
        .OnJson("/members/me", HttpStatusCode.OK, """{"alias":"Marlow","tier":"Paid"}""")
        .On(LogoutPath, (_, _) => new HttpResponseMessage(HttpStatusCode.NoContent));
    readonly MemoryCredentials _store = new();

    CommunitySession Session(Action<string>? browser = null) =>
        new(_store, _community, () => FakeCommunity.Endpoints, run => run(), browser);

    void Stored(string issuer, string refreshToken) =>
        _store.Secret = JsonSerializer.Serialize(new { Issuer = issuer, RefreshToken = refreshToken });

    [Fact]
    public async Task Without_a_session_there_is_no_access_token()
    {
        await Assert.ThrowsAsync<NotSignedInException>(() => Session().AccessTokenAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Signing_in_keeps_only_the_refresh_token_and_loads_the_profile()
    {
        var session = Session(FakeBrowser.Approving());

        await session.SignInAsync();

        Assert.True(session.IsSignedIn);
        Assert.False(session.IsBusy);
        Assert.Equal(new CommunityProfile("Marlow", "Paid"), session.Profile);
        Assert.Contains("\"RefreshToken\":\"rt-1\"", _store.Secret);
        Assert.DoesNotContain("at-1", _store.Secret);
    }

    [Fact]
    public async Task A_failed_sign_in_explains_itself_and_stays_signed_out()
    {
        var session = Session(FakeBrowser.Denying());

        await session.SignInAsync();

        Assert.False(session.IsSignedIn);
        Assert.Contains("Cancelled", session.Problem);
    }

    [Fact]
    public async Task A_stored_session_is_restored_silently_and_its_token_reused_until_it_expires()
    {
        Stored(FakeCommunity.Endpoints.Issuer, "rt-0");
        var session = Session();
        var signedIn = 0;
        session.SignedInChanged += () => signedIn++;

        await session.RestoreAsync();
        var first = await session.AccessTokenAsync(CancellationToken.None);
        var second = await session.AccessTokenAsync(CancellationToken.None);

        Assert.True(session.IsSignedIn);
        Assert.Equal(1, signedIn);
        Assert.Equal("Marlow", session.Profile?.Alias);
        Assert.Equal(("at-1", "at-1"), (first, second));
        Assert.Equal(1, _community.Calls(TokenPath));
        Assert.Equal("rt-0", FakeCommunity.Form(_community.Requests.First(r => r.Request.RequestUri!.AbsolutePath == TokenPath).Body)["refresh_token"]);
    }

    [Fact]
    public async Task A_token_about_to_expire_is_refreshed()
    {
        var community = new FakeCommunity().IssuesTokens(expiresIn: 10);
        Stored(FakeCommunity.Endpoints.Issuer, "rt-0");
        var session = new CommunitySession(_store, community, () => FakeCommunity.Endpoints, run => run());

        await session.AccessTokenAsync(CancellationToken.None);
        var next = await session.AccessTokenAsync(CancellationToken.None);

        Assert.Equal("at-2", next);
        Assert.Contains("rt-2", _store.Secret);
    }

    [Fact]
    public async Task A_session_for_another_Community_or_an_unreadable_one_does_not_count()
    {
        Stored("http://elsewhere.test/realms/photo", "rt-x");
        var session = Session();
        await session.RestoreAsync();
        Assert.False(session.IsSignedIn);

        _store.Secret = "not json";
        await session.RestoreAsync();
        Assert.False(session.IsSignedIn);
        Assert.Equal(0, _community.Calls(TokenPath));
    }

    [Fact]
    public async Task When_Keycloak_ends_the_session_Desktop_signs_out_and_forgets_it()
    {
        _community.OnJson(TokenPath, HttpStatusCode.BadRequest, """{"error":"invalid_grant"}""");
        Stored(FakeCommunity.Endpoints.Issuer, "rt-0");
        var session = Session();
        await session.RestoreAsync();

        await Assert.ThrowsAsync<NotSignedInException>(() => session.AccessTokenAsync(CancellationToken.None));

        Assert.False(session.IsSignedIn);
        Assert.Null(_store.Secret);
    }

    [Fact]
    public async Task Signing_out_revokes_the_Keycloak_session_and_clears_the_store()
    {
        Stored(FakeCommunity.Endpoints.Issuer, "rt-0");
        var session = Session();
        await session.RestoreAsync();

        await session.SignOutAsync();

        Assert.False(session.IsSignedIn);
        Assert.Null(session.Profile);
        Assert.Null(_store.Secret);
        Assert.Equal(1, _community.Calls(LogoutPath));
    }

    [Fact]
    public async Task Signing_out_without_a_session_touches_nothing()
    {
        await Session().SignOutAsync();

        Assert.Empty(_community.Requests);
    }

    [Fact]
    public async Task A_profile_request_Community_refuses_signs_the_Member_out()
    {
        _community.On("/members/me", (_, _) => new HttpResponseMessage(HttpStatusCode.Unauthorized));
        Stored(FakeCommunity.Endpoints.Issuer, "rt-0");
        var session = Session();

        await session.RestoreAsync();

        Assert.False(session.IsSignedIn);
    }

    [Fact]
    public async Task Offline_the_Member_stays_signed_in_and_the_problem_is_shown()
    {
        _community.On("/members/me", (_, _) => throw new HttpRequestException("No route to host"));
        Stored(FakeCommunity.Endpoints.Issuer, "rt-0");
        var session = Session();

        await session.RestoreAsync();

        Assert.True(session.IsSignedIn);
        Assert.Equal("No route to host", session.Problem);
    }

    [Fact]
    public async Task Api_requests_carry_the_bearer_token_to_the_configured_API()
    {
        Stored(FakeCommunity.Endpoints.Issuer, "rt-0");
        var session = Session();

        using var _ = await session.SendAsync(() => new HttpRequestMessage(HttpMethod.Get, session.ApiUrl("/members/me")), CancellationToken.None);

        var request = _community.Requests.Last().Request;
        Assert.Equal("http://api.test/members/me", request.RequestUri!.ToString());
        Assert.Equal("Bearer at-1", request.Headers.Authorization!.ToString());
    }
}
