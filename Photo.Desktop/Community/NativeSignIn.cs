using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;

namespace Photo.Desktop.Community;

/// <summary>A PKCE verifier and its S256 challenge (RFC 7636).</summary>
public sealed record Pkce(string Verifier, string Challenge)
{
    public static Pkce Create()
    {
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        return new Pkce(verifier, ChallengeFor(verifier));
    }

    public static string ChallengeFor(string verifier) => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    internal static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>What the browser brought back to the loopback redirect.</summary>
public abstract record SignInCallback
{
    public sealed record Code(string Value) : SignInCallback;
    public sealed record Denied(string Reason) : SignInCallback;
}

/// <summary>Tokens from Keycloak. The refresh token is the only part kept between runs.</summary>
public sealed record TokenSet(string AccessToken, DateTimeOffset AccessTokenExpires, string RefreshToken);

/// <summary>Keycloak answered the token request with an OAuth error (for example an expired or revoked session).</summary>
public sealed class TokenRejectedException(string error) : Exception($"Community sign-in was rejected ({error}).")
{
    public string Error { get; } = error;
}

/// <summary>
/// Signs a native app in through the system browser (RFC 8252): authorisation code with PKCE, redirected to a
/// one-shot listener on 127.0.0.1 at a random port. The password is only ever typed into Keycloak's own page.
/// </summary>
public sealed class NativeSignIn(HttpClient http, CommunityEndpoints endpoints, Action<string>? openBrowser = null)
{
    readonly Action<string> _openBrowser = openBrowser ?? (url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }));

    public const string Scope = "openid offline_access";
    static readonly TimeSpan BrowserTimeout = TimeSpan.FromMinutes(5);

    public static string AuthorizeUrl(CommunityEndpoints e, string redirectUri, Pkce pkce, string state) =>
        $"{e.Issuer}/protocol/openid-connect/auth?response_type=code" +
        $"&client_id={Uri.EscapeDataString(e.ClientId)}" +
        $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
        $"&scope={Uri.EscapeDataString(Scope)}" +
        $"&state={Uri.EscapeDataString(state)}" +
        $"&code_challenge={pkce.Challenge}&code_challenge_method=S256";

    /// <summary>Reads the redirect's query. A wrong state is treated as an attack, not a sign-in.</summary>
    public static SignInCallback ParseCallback(string query, string expectedState)
    {
        var q = HttpUtility.ParseQueryString(query);
        if (q["state"] != expectedState) return new SignInCallback.Denied("state mismatch");
        if (q["error"] is { } error) return new SignInCallback.Denied(q["error_description"] ?? error);
        return q["code"] is { Length: > 0 } code ? new SignInCallback.Code(code) : new SignInCallback.Denied("no code");
    }

    public async Task<TokenSet> SignInAsync(CancellationToken ct)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var redirectUri = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/callback";
        var pkce = Pkce.Create();
        var state = Pkce.Base64Url(RandomNumberGenerator.GetBytes(16));

        _openBrowser(AuthorizeUrl(endpoints, redirectUri, pkce, state));

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(BrowserTimeout);
        var callback = await ReceiveCallbackAsync(listener, state, timeout.Token);
        return callback switch
        {
            SignInCallback.Code c => await ExchangeCodeAsync(c.Value, redirectUri, pkce.Verifier, ct),
            SignInCallback.Denied d => throw new TokenRejectedException(d.Reason),
            _ => throw new UnreachableException(),
        };
    }

    /// <summary>Waits for the browser's redirect, ignoring stray requests such as /favicon.ico.</summary>
    static async Task<SignInCallback> ReceiveCallbackAsync(TcpListener listener, string state, CancellationToken ct)
    {
        while (true)
        {
            using var client = await listener.AcceptTcpClientAsync(ct);
            await using var stream = client.GetStream();
            var target = await ReadRequestTargetAsync(stream, ct);
            if (CallbackQuery(target) is not { } query)
            {
                await WriteAsync(stream, 404, "Not found", ct);
                continue;
            }

            var result = ParseCallback(query, state);
            await WriteAsync(stream, 200, result is SignInCallback.Code ? SignedInMessage : NotSignedInMessage, ct);
            return result;
        }
    }

    const string SignedInMessage = "Signed in to Talovyn Community. You can close this tab and return to Talovyn Desktop.";
    const string NotSignedInMessage = "Sign-in did not complete. You can close this tab and try again from Talovyn Desktop.";

    /// <summary>The path and query of an HTTP request line ("GET /callback?code=… HTTP/1.1").</summary>
    static async Task<string> ReadRequestTargetAsync(Stream stream, CancellationToken ct)
    {
        using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
        var requestLine = await reader.ReadLineAsync(ct) ?? "";
        return requestLine.Split(' ') is [_, var target, ..] ? target : "";
    }

    /// <summary>The query of a request to /callback, or null for anything else (such as /favicon.ico).</summary>
    internal static string? CallbackQuery(string target)
    {
        if (!target.StartsWith("/callback", StringComparison.Ordinal)) return null;
        var q = target.IndexOf('?');
        return q < 0 ? "" : target[(q + 1)..];
    }

    static async Task WriteAsync(Stream stream, int status, string message, CancellationToken ct)
    {
        var body = $"<!doctype html><meta charset=utf-8><title>Talovyn Desktop</title><body style=\"font-family:sans-serif;margin:3rem\"><p>{WebUtility.HtmlEncode(message)}</p>";
        var bytes = Encoding.UTF8.GetBytes(body);
        var head = $"HTTP/1.1 {status} {(status == 200 ? "OK" : "Not Found")}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), ct);
        await stream.WriteAsync(bytes, ct);
    }

    Task<TokenSet> ExchangeCodeAsync(string code, string redirectUri, string verifier, CancellationToken ct) =>
        TokenRequestAsync(new()
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = endpoints.ClientId,
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["code_verifier"] = verifier,
        }, ct);

    public Task<TokenSet> RefreshAsync(string refreshToken, CancellationToken ct) =>
        TokenRequestAsync(new()
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = endpoints.ClientId,
            ["refresh_token"] = refreshToken,
        }, ct);

    /// <summary>Ends the Keycloak session behind the refresh token. Best effort: signing out locally never waits on it.</summary>
    public async Task RevokeAsync(string refreshToken, CancellationToken ct)
    {
        try
        {
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = endpoints.ClientId,
                ["refresh_token"] = refreshToken,
            });
            await http.PostAsync($"{endpoints.Issuer}/protocol/openid-connect/logout", content, ct);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { }
    }

    async Task<TokenSet> TokenRequestAsync(Dictionary<string, string> form, CancellationToken ct)
    {
        using var content = new FormUrlEncodedContent(form);
        using var response = await http.PostAsync($"{endpoints.Issuer}/protocol/openid-connect/token", content, ct);
        var json = await response.Content.ReadAsStringAsync(ct);
        return ParseTokenResponse((int)response.StatusCode, json, DateTimeOffset.UtcNow);
    }

    public static TokenSet ParseTokenResponse(int status, string json, DateTimeOffset now)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (status is < 200 or >= 300 || root.TryGetProperty("error", out _))
            throw new TokenRejectedException(root.TryGetProperty("error", out var e) ? e.GetString() ?? "error" : $"HTTP {status}");

        var expiresIn = root.TryGetProperty("expires_in", out var exp) ? exp.GetInt32() : 60;
        return new TokenSet(
            root.GetProperty("access_token").GetString()!,
            now.AddSeconds(expiresIn),
            root.GetProperty("refresh_token").GetString()!);
    }
}
