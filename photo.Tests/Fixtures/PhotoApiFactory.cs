using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using photo.Infrastructure.Data;
using photo.Infrastructure.Features.ImageIngest;
using photo.Infrastructure.Features.ImageServing;
using photo.Tests.Features.ImageIngest;
using Testcontainers.Keycloak;
using Testcontainers.PostgreSql;
using Xunit;

namespace photo.Tests.Fixtures;

public class PhotoApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .Build();

    private readonly KeycloakContainer _keycloak = new KeycloakBuilder("quay.io/keycloak/keycloak:21.1")
        .Build();

    private string _keycloakBaseUrl = string.Empty;

    internal InMemoryBlobStorageService Blobs { get; } = new();

    /// <summary>The real renderer, recording each watermark it applies.</summary>
    internal RecordingImageRenderer Renderer { get; } = new(new ImageRenderer());

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:photo"] = _postgres.GetConnectionString(),
                ["Keycloak:realm"] = KeycloakRealmSetup.Realm,
                ["Keycloak:auth-server-url"] = _keycloakBaseUrl,
                ["Keycloak:ssl-required"] = "none",
                ["Keycloak:resource"] = KeycloakRealmSetup.FrontendClientId,
                ["Keycloak:verify-token-audience"] = "false",
                ["KeycloakAdmin:BaseUrl"] = _keycloakBaseUrl.TrimEnd('/'),
                ["KeycloakAdmin:Realm"] = KeycloakRealmSetup.Realm,
                ["KeycloakAdmin:AdminUsername"] = "admin",
                ["KeycloakAdmin:AdminPassword"] = "admin",
            });
        });

        builder.ConfigureServices(services =>
        {
            var descriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(DbContextOptions<PhotoDbContext>));

            if (descriptor is not null)
                services.Remove(descriptor);

            services.AddDbContext<PhotoDbContext>(options =>
                options.UseNpgsql(_postgres.GetConnectionString()));

            services.RemoveAll<IBlobStorageService>();
            services.AddSingleton<IBlobStorageService>(Blobs);

            services.RemoveAll<IImageRenderer>();
            services.AddSingleton<IImageRenderer>(Renderer);

            // WebApplicationFactory replaces the JwtBearer backchannel handler with one
            // that routes to the test server. Override it so OIDC discovery reaches the
            // real Keycloak container. Also disable HTTPS metadata and claim mapping so
            // the raw "sub" claim is preserved.
            services.PostConfigureAll<JwtBearerOptions>(options =>
            {
                options.BackchannelHttpHandler = new HttpClientHandler();
                options.RequireHttpsMetadata = false;
                options.MapInboundClaims = false;
            });
        });
    }

    public Task AssignSiteAdminRoleAsync(Guid userId) => AssignRoleAsync(userId, "SiteAdmin");

    public Task AssignGroupAdminRoleAsync(Guid userId) => AssignRoleAsync(userId, "GroupAdmin");

    private async Task AssignRoleAsync(Guid userId, string roleName)
    {
        using var http = new HttpClient();

        // Get admin token for Keycloak master realm
        var tokenResp = await http.PostAsync(
            $"{_keycloakBaseUrl}realms/master/protocol/openid-connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "password",
                ["client_id"] = "admin-cli",
                ["username"] = "admin",
                ["password"] = "admin",
            }));
        tokenResp.EnsureSuccessStatusCode();
        var tokenBody = await tokenResp.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        var adminToken = tokenBody.GetProperty("access_token").GetString()!;

        // Fetch the role definition
        using var roleReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"{_keycloakBaseUrl}admin/realms/{KeycloakRealmSetup.Realm}/roles/{roleName}");
        roleReq.Headers.Authorization = new("Bearer", adminToken);
        var roleResp = await http.SendAsync(roleReq);
        roleResp.EnsureSuccessStatusCode();
        var roleJson = await roleResp.Content.ReadAsStringAsync();

        // Assign the role to the user
        using var assignReq = new HttpRequestMessage(
            HttpMethod.Post,
            $"{_keycloakBaseUrl}admin/realms/{KeycloakRealmSetup.Realm}/users/{userId}/role-mappings/realm");
        assignReq.Headers.Authorization = new("Bearer", adminToken);
        assignReq.Content = new StringContent(
            $"[{roleJson}]",
            System.Text.Encoding.UTF8,
            "application/json");
        var assignResp = await http.SendAsync(assignReq);
        assignResp.EnsureSuccessStatusCode();
    }

    public PhotoDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<PhotoDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

        return new PhotoDbContext(options);
    }

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _keycloak.StartAsync());

        _keycloakBaseUrl = _keycloak.GetBaseAddress();

        var setup = new KeycloakRealmSetup(_keycloakBaseUrl.TrimEnd('/'));
        await setup.RunAsync();

        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PhotoDbContext>();
        await db.Database.MigrateAsync();
    }

    public new async Task DisposeAsync()
    {
        await _postgres.DisposeAsync();
        await _keycloak.DisposeAsync();
        await base.DisposeAsync();
    }
}
