using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using photo.Infrastructure.Data;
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
