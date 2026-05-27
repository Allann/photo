using Microsoft.EntityFrameworkCore;
using photo.Infrastructure.Data;

namespace photo.Api.Features.Health;

public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/health/db", async (PhotoDbContext db) =>
        {
            var canConnect = await db.Database.CanConnectAsync();
            return canConnect
                ? Results.Ok(new { status = "healthy", database = "connected" })
                : Results.Problem("Database unreachable", statusCode: 503);
        })
        .WithName("DatabaseHealth")
        .WithTags("Health");

        return app;
    }
}
