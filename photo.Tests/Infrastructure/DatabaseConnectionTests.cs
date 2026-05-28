using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Infrastructure;

[Collection(PhotoApiCollection.Name)]
public class DatabaseConnectionTests(PhotoApiFactory factory)
{
    [Fact]
    public async Task CanConnectToDatabase()
    {
        await using var db = factory.CreateDbContext();
        var canConnect = await db.Database.CanConnectAsync();
        Assert.True(canConnect);
    }

    [Fact]
    public async Task HealthEndpointReturnsConnectedStatus()
    {
        var client = factory.CreateClient();
        var response = await client.GetAsync("/health/db");
        response.EnsureSuccessStatusCode();
    }
}
