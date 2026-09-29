using System.Web;
using Photo.Desktop.Community;

namespace Photo.Desktop.Tests;

public sealed class NativeSignInTests
{
    static readonly CommunityEndpoints Endpoints = new("http://localhost:5000", "http://localhost:8080/realms/photo", "photo-desktop");

    [Fact]
    public void Pkce_challenge_is_the_S256_of_the_verifier()
    {
        // RFC 7636 appendix B.
        Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", Pkce.ChallengeFor("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"));
    }

    [Fact]
    public void Pkce_verifiers_are_unique_and_url_safe()
    {
        var a = Pkce.Create();
        var b = Pkce.Create();

        Assert.NotEqual(a.Verifier, b.Verifier);
        Assert.Matches("^[A-Za-z0-9_-]{43}$", a.Verifier);
        Assert.Equal(Pkce.ChallengeFor(a.Verifier), a.Challenge);
    }

    [Fact]
    public void Authorize_url_asks_Keycloak_for_a_code_with_PKCE_and_a_loopback_redirect()
    {
        var pkce = Pkce.Create();

        var url = new Uri(NativeSignIn.AuthorizeUrl(Endpoints, "http://127.0.0.1:53123/callback", pkce, "st"));
        var q = HttpUtility.ParseQueryString(url.Query);

        Assert.Equal("/realms/photo/protocol/openid-connect/auth", url.AbsolutePath);
        Assert.Equal("code", q["response_type"]);
        Assert.Equal("photo-desktop", q["client_id"]);
        Assert.Equal("http://127.0.0.1:53123/callback", q["redirect_uri"]);
        Assert.Equal("S256", q["code_challenge_method"]);
        Assert.Equal(pkce.Challenge, q["code_challenge"]);
        Assert.Equal("st", q["state"]);
        Assert.Contains("offline_access", q["scope"]);
    }

    [Fact]
    public void Callback_with_the_expected_state_yields_the_code()
    {
        var result = NativeSignIn.ParseCallback("state=abc&session_state=x&code=the-code", "abc");

        Assert.Equal(new SignInCallback.Code("the-code"), result);
    }

    [Fact]
    public void Callback_with_another_state_is_refused_even_with_a_code()
    {
        var result = NativeSignIn.ParseCallback("state=forged&code=stolen", "abc");

        Assert.IsType<SignInCallback.Denied>(result);
    }

    [Fact]
    public void Callback_carrying_an_error_is_denied_with_its_description()
    {
        var result = NativeSignIn.ParseCallback("state=abc&error=access_denied&error_description=User%20cancelled", "abc");

        Assert.Equal(new SignInCallback.Denied("User cancelled"), result);
    }

    [Fact]
    public void Token_response_is_read_with_its_expiry()
    {
        var now = new DateTimeOffset(2026, 9, 29, 10, 0, 0, TimeSpan.Zero);

        var tokens = NativeSignIn.ParseTokenResponse(200, """{"access_token":"at","expires_in":300,"refresh_token":"rt"}""", now);

        Assert.Equal(new TokenSet("at", now.AddMinutes(5), "rt"), tokens);
    }

    [Fact]
    public void Token_error_is_raised_as_rejected()
    {
        var e = Assert.Throws<TokenRejectedException>(() =>
            NativeSignIn.ParseTokenResponse(400, """{"error":"invalid_grant","error_description":"Token is not active"}""", DateTimeOffset.UtcNow));

        Assert.Equal("invalid_grant", e.Error);
    }

    [Fact]
    public void Endpoints_prefer_settings_over_defaults_and_trim_trailing_slashes()
    {
        var e = CommunityEndpoints.Resolve("https://api.example.test/", null);

        if (!CommunityEndpoints.FromEnvironment)
        {
            Assert.Equal("https://api.example.test", e.ApiUrl);
            Assert.Equal(CommunityEndpoints.DefaultIssuer, e.Issuer);
        }
        Assert.Equal(CommunityEndpoints.DesktopClientId, e.ClientId);
    }
}
