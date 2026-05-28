using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using photo.Infrastructure.Data;
using Testcontainers.PostgreSql;
using Xunit;

namespace photo.Tests.Fixtures;

public class PhotoApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .Build();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            var descriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(DbContextOptions<PhotoDbContext>));

            if (descriptor is not null)
                services.Remove(descriptor);

            services.AddDbContext<PhotoDbContext>(options =>
                options.UseNpgsql(_postgres.GetConnectionString()));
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
        await _postgres.StartAsync();

        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PhotoDbContext>();
        await db.Database.MigrateAsync();
    }

    public new async Task DisposeAsync()
    {
        await _postgres.DisposeAsync();
        await base.DisposeAsync();
    }
}
