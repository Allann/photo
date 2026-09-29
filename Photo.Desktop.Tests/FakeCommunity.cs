using System.Net;
using System.Text;
using System.Web;
using Photo.Desktop.Community;

namespace Photo.Desktop.Tests;

/// <summary>Stands in for Keycloak and the Community API: answers by path, records every request.</summary>
sealed class FakeCommunity : HttpMessageHandler
{
    public static readonly CommunityEndpoints Endpoints = new("http://api.test", "http://kc.test/realms/photo", "photo-desktop");

    public readonly List<(HttpRequestMessage Request, string Body)> Requests = [];
    readonly Dictionary<string, Func<HttpRequestMessage, string, HttpResponseMessage>> _routes = [];

    public FakeCommunity On(string path, Func<HttpRequestMessage, string, HttpResponseMessage> answer)
    {
        _routes[path] = answer;
        return this;
    }

    public FakeCommunity OnJson(string path, HttpStatusCode status, string json) => On(path, (_, _) => Json(status, json));

    /// <summary>A token endpoint handing out a fresh access token (and a rotated refresh token) each time.</summary>
    public FakeCommunity IssuesTokens(int expiresIn = 300)
    {
        var n = 0;
        return On("/realms/photo/protocol/openid-connect/token", (_, _) =>
        {
            n++;
            return Json(HttpStatusCode.OK, $$"""{"access_token":"at-{{n}}","expires_in":{{expiresIn}},"refresh_token":"rt-{{n}}"}""");
        });
    }

    public int Calls(string path) => Requests.Count(r => r.Request.RequestUri!.AbsolutePath == path);

    public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static Dictionary<string, string> Form(string body) =>
        HttpUtility.ParseQueryString(body) is var q ? q.AllKeys.ToDictionary(k => k!, k => q[k]!) : [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
        Requests.Add((request, body));
        return _routes.TryGetValue(request.RequestUri!.AbsolutePath, out var answer)
            ? answer(request, body)
            : new HttpResponseMessage(HttpStatusCode.NotFound);
    }
}

/// <summary>An in-memory credential store.</summary>
sealed class MemoryCredentials : ICredentialStore
{
    public string? Secret { get; set; }
    public string? Read() => Secret;
    public void Write(string secret) => Secret = secret;
    public void Delete() => Secret = null;
}

/// <summary>A "browser" that follows the sign-in redirect straight back to Desktop's loopback listener.</summary>
static class FakeBrowser
{
    /// <summary>Visits the loopback page (after a stray favicon request) with Keycloak's answer.</summary>
    public static Action<string> Approving(string code = "the-code", string? forgedState = null) => authorizeUrl =>
        _ = Task.Run(async () =>
        {
            var q = HttpUtility.ParseQueryString(new Uri(authorizeUrl).Query);
            var redirect = new Uri(q["redirect_uri"]!);
            using var http = new HttpClient();
            await http.GetAsync(new Uri(redirect, "/favicon.ico"));
            await http.GetAsync($"{redirect}?state={Uri.EscapeDataString(forgedState ?? q["state"]!)}&code={code}");
        });

    public static Action<string> Denying() => authorizeUrl =>
        _ = Task.Run(async () =>
        {
            var q = HttpUtility.ParseQueryString(new Uri(authorizeUrl).Query);
            using var http = new HttpClient();
            await http.GetAsync($"{q["redirect_uri"]}?state={q["state"]}&error=access_denied&error_description=Cancelled");
        });
}
