using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using photo.Domain.Features.ImageIngest;
using photo.Infrastructure.Data;
using photo.Infrastructure.Features.Identity;
using photo.Infrastructure.Features.ImageIngest;
using photo.Infrastructure.Features.ImageServing;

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

        services.AddScoped<IBlobStorageService, AzureBlobStorageService>();
        services.AddScoped<IImageIngestService, ImageIngestService>();
        services.AddSingleton<IImageRenderer, ImageRenderer>();

        return services;
    }
}
