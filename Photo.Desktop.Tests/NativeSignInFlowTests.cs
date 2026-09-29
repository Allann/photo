using System.Net;
using System.Web;
using Photo.Desktop.Community;

namespace Photo.Desktop.Tests;

/// <summary>The whole loopback sign-in: a fake browser calls Desktop's listener, a fake Keycloak issues tokens.</summary>
public sealed class NativeSignInFlowTests
{
    readonly FakeCommunity _keycloak = new FakeCommunity().IssuesTokens();

    NativeSignIn SignIn(Action<string> browser) => new(new HttpClient(_keycloak), FakeCommunity.Endpoints, browser);

    [Fact]
    public async Task Sign_in_exchanges_the_code_with_the_PKCE_verifier_matching_the_challenge()
    {
        string? challenge = null;
        var browser = FakeBrowser.Approving("abc");

        var tokens = await SignIn(url =>
        {
            challenge = HttpUtility.ParseQueryString(new Uri(url).Query)["code_challenge"];
            browser(url);
        }).SignInAsync(CancellationToken.None);

        Assert.Equal("at-1", tokens.AccessToken);
        Assert.Equal("rt-1", tokens.RefreshToken);
        var form = FakeCommunity.Form(_keycloak.Requests.Single().Body);
        Assert.Equal("authorization_code", form["grant_type"]);
        Assert.Equal("abc", form["code"]);
        Assert.Equal(challenge, Pkce.ChallengeFor(form["code_verifier"]));
        Assert.StartsWith("http://127.0.0.1:", form["redirect_uri"]);
    }

    [Fact]
    public async Task A_callback_with_a_forged_state_is_rejected_and_no_code_is_exchanged()
    {
        var e = await Assert.ThrowsAsync<TokenRejectedException>(() =>
            SignIn(FakeBrowser.Approving(forgedState: "forged")).SignInAsync(CancellationToken.None));

        Assert.Equal("state mismatch", e.Error);
        Assert.Empty(_keycloak.Requests);
    }

    [Fact]
    public async Task Cancelling_on_the_Keycloak_page_is_reported()
    {
        var e = await Assert.ThrowsAsync<TokenRejectedException>(() => SignIn(FakeBrowser.Denying()).SignInAsync(CancellationToken.None));

        Assert.Equal("Cancelled", e.Error);
    }

    [Fact]
    public async Task Giving_up_on_the_browser_cancels_the_wait()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SignIn(_ => { }).SignInAsync(cts.Token));
    }

    [Fact]
    public async Task Refresh_sends_the_refresh_token_for_the_desktop_client()
    {
        var tokens = await SignIn(_ => { }).RefreshAsync("rt-0", CancellationToken.None);

        Assert.Equal("at-1", tokens.AccessToken);
        var form = FakeCommunity.Form(_keycloak.Requests.Single().Body);
        Assert.Equal(("refresh_token", "rt-0", "photo-desktop"), (form["grant_type"], form["refresh_token"], form["client_id"]));
    }

    [Fact]
    public async Task Revoke_ends_the_Keycloak_session_and_ignores_network_trouble()
    {
        _keycloak.On("/realms/photo/protocol/openid-connect/logout", (_, _) => new HttpResponseMessage(HttpStatusCode.NoContent));
        await SignIn(_ => { }).RevokeAsync("rt-9", CancellationToken.None);
        Assert.Equal("rt-9", FakeCommunity.Form(_keycloak.Requests.Single().Body)["refresh_token"]);

        var offline = new NativeSignIn(new HttpClient(new Offline()), FakeCommunity.Endpoints, _ => { });
        await offline.RevokeAsync("rt-9", CancellationToken.None);
    }

    [Theory]
    [InlineData("/callback?code=1&state=s", "code=1&state=s")]
    [InlineData("/callback", "")]
    [InlineData("/favicon.ico", null)]
    public void Only_the_callback_path_carries_the_answer(string target, string? query) =>
        Assert.Equal(query, NativeSignIn.CallbackQuery(target));

    sealed class Offline : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new HttpRequestException("offline");
    }
}
