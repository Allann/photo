using Microsoft.EntityFrameworkCore;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Infrastructure;

public class MigrationTests(PhotoApiFactory factory) : IClassFixture<PhotoApiFactory>
{
    [Fact]
    public async Task Migration_CreatesAllExpectedTables()
    {
        await using var db = factory.CreateDbContext();

        // Verify each table is queryable (migration created the schema)
        Assert.Equal(0, await db.Users.CountAsync());
        Assert.Equal(0, await db.TaxonomyNodes.CountAsync());
        Assert.Equal(0, await db.ReparentProposals.CountAsync());
        Assert.Equal(0, await db.Groups.CountAsync());
        Assert.Equal(0, await db.GroupTaxonomies.CountAsync());
    }
}
