namespace Photo.Desktop.Community;

/// <summary>
/// Where Community lives. The AppHost passes the running API and Keycloak realm as environment variables;
/// otherwise the Community settings apply (defaults suit a local AppHost on the standard Keycloak port).
/// </summary>
public sealed record CommunityEndpoints(string ApiUrl, string Issuer, string ClientId)
{
    public const string DesktopClientId = "photo-desktop";
    public const string ApiUrlVariable = "TALOVYN_COMMUNITY_API_URL";
    public const string IssuerVariable = "TALOVYN_COMMUNITY_ISSUER";
    public const string DefaultApiUrl = "http://localhost:5000";
    public const string DefaultIssuer = "http://localhost:8080/realms/photo";

    public static CommunityEndpoints Resolve(string? apiUrlSetting, string? issuerSetting) => new(
        Clean(Environment.GetEnvironmentVariable(ApiUrlVariable)) ?? Clean(apiUrlSetting) ?? DefaultApiUrl,
        Clean(Environment.GetEnvironmentVariable(IssuerVariable)) ?? Clean(issuerSetting) ?? DefaultIssuer,
        DesktopClientId);

    /// <summary>True when the AppHost chose the endpoints, so the settings fields are informational.</summary>
    public static bool FromEnvironment =>
        Clean(Environment.GetEnvironmentVariable(ApiUrlVariable)) is not null || Clean(Environment.GetEnvironmentVariable(IssuerVariable)) is not null;

    static string? Clean(string? url) => string.IsNullOrWhiteSpace(url) ? null : url.Trim().TrimEnd('/');
}
