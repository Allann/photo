using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using photo.Api.Features.Auth;
using photo.Api.Features.DevSeed;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.DevSeed;

/// <summary>
/// Its own containers, not the shared collection: the seed claims fixed slugs, aliases and emails, and the
/// assertions count whole tables.
/// </summary>
public class DevSeederTests(PhotoApiFactory factory) : IClassFixture<PhotoApiFactory>
{
    private async Task RunSeederAsync()
    {
        var seeder = new DevSeeder(factory.Services.GetRequiredService<IServiceScopeFactory>(), new FailOnErrorLogger());
        await seeder.StartAsync(CancellationToken.None);
        await seeder.ExecuteTask!;
    }

    [Fact]
    public async Task Seeds_an_empty_Community_once_with_Members_who_can_sign_in()
    {
        await RunSeederAsync();

        await using (var db = factory.CreateDbContext())
        {
            Assert.Equal(DevSeeder.MemberCount, await db.Users.CountAsync());
            Assert.Equal(4, await db.Groups.CountAsync());
            Assert.Equal(DevSeeder.WorkCount, await db.Works.CountAsync());
            Assert.Equal(DevSeeder.WorkCount + 1, await db.WorkVersions.CountAsync());
            Assert.True(await db.Posts.AnyAsync(p => p.FollowsVersionNumber == 1), "expected a Follow-up Post");
            Assert.True(await db.Critiques.AnyAsync());
            Assert.Equal(1, await db.Series.CountAsync());
            Assert.Equal(1, await db.Events.CountAsync());
        }

        // Every Version went through real ingest: a Master and a Thumbnail each.
        Assert.True(factory.Blobs.Uploads.Count >= (DevSeeder.WorkCount + 1) * 2);

        // The seeded Site Admin can sign in with the documented password and reach admin endpoints.
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest("wren@talovyn.test", DevSeeder.Password));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/admin/groups")).StatusCode);

        // A second start (the API restarting) changes nothing.
        await RunSeederAsync();
        await using (var db = factory.CreateDbContext())
        {
            Assert.Equal(DevSeeder.MemberCount, await db.Users.CountAsync());
            Assert.Equal(DevSeeder.WorkCount, await db.Works.CountAsync());
        }
    }

    /// <summary>The seeder swallows its own failures so the API stays up; a test must see them.</summary>
    private sealed class FailOnErrorLogger : ILogger<DevSeeder>
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Error) throw new Xunit.Sdk.XunitException($"{formatter(state, exception)}: {exception}");
        }
    }
}
