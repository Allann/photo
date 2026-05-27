using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using photo.Infrastructure.Data;

namespace photo.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        string connectionString)
    {
        services.AddDbContext<PhotoDbContext>(options =>
            options.UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(PhotoDbContext).Assembly.FullName)));

        return services;
    }
}
