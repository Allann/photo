using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Photo.Desktop.Services;

namespace Photo.Desktop.Community;

/// <summary>The signed-in Member as Community reports them. <see cref="ExhibitLimit"/> is null when unlimited.</summary>
public sealed record CommunityProfile(string Alias, string Tier, int? ExhibitLimit = null)
{
    public bool IsPaidTier => Tier == "Paid";
}

/// <summary>Community needs a signed-in Member for this; the local library carries on regardless.</summary>
public sealed class NotSignedInException() : Exception("Sign in to Community first.");

/// <summary>
/// The Member's Community connection (ADR-0009): optional, free for every tier, and never needed by the local
/// library. Holds the session in memory, keeps only the refresh token in the OS credential store, refreshes
/// the access token silently, and treats being offline as "signed in, Community unreachable".
/// </summary>
public sealed partial class CommunitySession : ObservableObject
{
    public static CommunitySession Instance { get; } = new(new CredentialStore(), null, EndpointsFromSettings,
        action => Dispatcher.UIThread.Post(action));

    readonly ICredentialStore _store;
    readonly HttpClient _http;
    readonly Func<CommunityEndpoints> _endpoints;
    readonly Action<Action> _onUiThread;
    readonly Action<string>? _openBrowser;
    readonly SemaphoreSlim _tokenLock = new(1, 1);
    TokenSet? _tokens;
    CancellationTokenSource? _signIn;

    [ObservableProperty] public partial bool IsSignedIn { get; private set; }
    [ObservableProperty] public partial bool IsBusy { get; private set; }
    [ObservableProperty] public partial CommunityProfile? Profile { get; private set; }
    [ObservableProperty] public partial string? Problem { get; private set; }

    /// <summary>Raised on the UI thread whenever the Member signs in or out.</summary>
    public event Action? SignedInChanged;

    /// <param name="handler">HTTP for Keycloak and the API; null for the real network.</param>
    /// <param name="onUiThread">Runs session-state changes on the UI thread (tests run them inline).</param>
    /// <param name="openBrowser">Opens the sign-in page; null for the system browser.</param>
    internal CommunitySession(ICredentialStore store, HttpMessageHandler? handler, Func<CommunityEndpoints> endpoints,
        Action<Action> onUiThread, Action<string>? openBrowser = null)
    {
        _store = store;
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromSeconds(60);
        _endpoints = endpoints;
        _onUiThread = onUiThread;
        _openBrowser = openBrowser;
    }

    static CommunityEndpoints EndpointsFromSettings()
    {
        var s = UiSettings.Instance.Settings;
        return CommunityEndpoints.Resolve(s.CommunityApiUrl, s.CommunityIssuer);
    }

    public CommunityEndpoints Endpoints => _endpoints();

    NativeSignIn Auth => new(_http, Endpoints, _openBrowser);

    /// <summary>Restores a stored session at startup without opening a browser.</summary>
    public async Task RestoreAsync()
    {
        if (StoredRefreshToken() is null) return;
        Set(signedIn: true);
        await RefreshProfileAsync();
    }

    public async Task SignInAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        Problem = null;
        _signIn = new CancellationTokenSource();
        try
        {
            var tokens = await Auth.SignInAsync(_signIn.Token);
            await _tokenLock.WaitAsync();
            try { Keep(tokens); }
            finally { _tokenLock.Release(); }
            Set(signedIn: true);
            await RefreshProfileAsync();
        }
        catch (OperationCanceledException) { Problem = null; }
        catch (Exception e) { Problem = e.Message; }
        finally
        {
            IsBusy = false;
            _signIn = null;
        }
    }

    /// <summary>Stops waiting for the browser (the Member closed it or changed their mind).</summary>
    public void CancelSignIn() => _signIn?.Cancel();

    public async Task SignOutAsync()
    {
        var refresh = _tokens?.RefreshToken ?? StoredRefreshToken();
        ForgetSession();
        if (refresh is not null) await Auth.RevokeAsync(refresh, CancellationToken.None);
    }

    /// <summary>A current access token, refreshed when it is about to expire.</summary>
    public async Task<string> AccessTokenAsync(CancellationToken ct)
    {
        await _tokenLock.WaitAsync(ct);
        try
        {
            return FreshAccessToken() ?? await RefreshAccessTokenAsync(ct);
        }
        finally { _tokenLock.Release(); }
    }

    string? FreshAccessToken() =>
        _tokens is { } t && t.AccessTokenExpires > DateTimeOffset.UtcNow.AddSeconds(30) ? t.AccessToken : null;

    async Task<string> RefreshAccessTokenAsync(CancellationToken ct)
    {
        var refresh = _tokens?.RefreshToken ?? StoredRefreshToken() ?? throw new NotSignedInException();
        try
        {
            Keep(await Auth.RefreshAsync(refresh, ct));
            return _tokens!.AccessToken;
        }
        catch (TokenRejectedException)
        {
            // The session was ended in Keycloak (expired, revoked, or the Member was deleted).
            _onUiThread(ForgetSession);
            throw new NotSignedInException();
        }
    }

    public async Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> build, CancellationToken ct)
    {
        using var request = build();
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await AccessTokenAsync(ct));
        return await _http.SendAsync(request, ct);
    }

    public string ApiUrl(string path) => $"{Endpoints.ApiUrl}{path}";

    public async Task RefreshProfileAsync()
    {
        try
        {
            using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, ApiUrl("/members/me")), CancellationToken.None);
            await ApplyProfileAsync(response);
        }
        catch (NotSignedInException) { }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            // Offline: stay signed in; sharing waits until Community is reachable.
            Problem = e.Message;
        }
    }

    async Task ApplyProfileAsync(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            ForgetSession();
            return;
        }
        response.EnsureSuccessStatusCode();
        var me = await response.Content.ReadFromJsonAsync<JsonElement>();
        Profile = new CommunityProfile(me.GetProperty("alias").GetString() ?? "", me.GetProperty("tier").GetString() ?? "",
            me.TryGetProperty("exhibitLimit", out var limit) && limit.ValueKind == JsonValueKind.Number ? limit.GetInt32() : null);
        Problem = null;
    }

    void Keep(TokenSet tokens)
    {
        _tokens = tokens;
        _store.Write(JsonSerializer.Serialize(new StoredSession(Endpoints.Issuer, tokens.RefreshToken)));
    }

    string? StoredRefreshToken()
    {
        var stored = ReadStoredSession();
        // A session for another Community (a different issuer) does not apply here.
        return stored?.Issuer == Endpoints.Issuer ? stored.RefreshToken : null;
    }

    StoredSession? ReadStoredSession()
    {
        try { return _store.Read() is { } raw ? JsonSerializer.Deserialize<StoredSession>(raw) : null; }
        catch (JsonException) { return null; }
    }

    void ForgetSession()
    {
        _tokens = null;
        _store.Delete();
        Profile = null;
        Set(signedIn: false);
    }

    void Set(bool signedIn)
    {
        if (IsSignedIn == signedIn) return;
        IsSignedIn = signedIn;
        SignedInChanged?.Invoke();
    }

    sealed record StoredSession(string Issuer, string RefreshToken);
}
