using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using photo.Infrastructure.Data;
using photo.Infrastructure.Features.Identity;

namespace photo.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("photo")
            ?? throw new InvalidOperationException("Connection string 'photo' is not configured.");

        services.AddDbContext<PhotoDbContext>(options =>
            options.UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(PhotoDbContext).Assembly.FullName)));

        services.Configure<KeycloakAdminOptions>(configuration.GetSection("KeycloakAdmin"));

        services.AddHttpClient<IKeycloakAdminService, KeycloakAdminService>();
        services.AddHttpClient<IKeycloakTokenService, KeycloakTokenService>();

        return services;
    }
}
