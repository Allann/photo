using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.Posts;
using photo.Api.Features.Works;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Works;

/// <summary>What Talovyn Desktop reads back about Works it shared (ADR-0009), and retry-safe Versions.</summary>
[Collection(PhotoApiCollection.Name)]
public class CommunityStatusTests(PhotoApiFactory factory)
{
    private static async Task<HttpResponseMessage> AddVersionWithKeyAsync(HttpClient client, Guid workId, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/works/{workId}/versions")
        {
            Content = TestImages.VersionForm(TestImages.JpegWithExif(), "re-edit"),
        };
        request.Headers.Add(WorkEndpoints.IdempotencyKeyHeader, key);
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task AddVersion_RetriedWithSameKey_AddsOneVersion()
    {
        var client = (await factory.MemberAsync()).Client(factory);
        var work = await client.ShareWorkAsync();
        var key = Guid.NewGuid().ToString();

        var first = await AddVersionWithKeyAsync(client, work.Id, key);
        var retry = await AddVersionWithKeyAsync(client, work.Id, key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        var created = (await first.Content.ReadFromJsonAsync<WorkResponse>())!;
        var returned = (await retry.Content.ReadFromJsonAsync<WorkResponse>())!;
        Assert.Equal(2, returned.Versions.Count);
        Assert.Equal(created.CurrentVersion.Id, created.SharedVersionId);
        Assert.Equal(created.SharedVersionId, returned.SharedVersionId);
    }

    [Fact]
    public async Task AddVersion_InvalidKey_IsRejected()
    {
        var client = (await factory.MemberAsync()).Client(factory);
        var work = await client.ShareWorkAsync();

        var response = await AddVersionWithKeyAsync(client, work.Id, "nope");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Status_ReportsExhibitedPostsCritiquesAndGroupsPerVersion()
    {
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync("Coastal Light");
        var author = (await factory.MemberAsync()).Client(factory);
        await author.JoinAsync(group.Id);
        var work = await author.ShareWorkAsync();
        var v2 = await author.AddVersionAsync(work.Id);
        await author.PutAsync($"/works/{work.Id}/exhibited", null);
        var post = await author.PostAsJsonAsync($"/groups/{group.Id}/posts", new CreatePostRequest(work.Id, v2.CurrentVersion.Id, true, true));
        var postId = (await post.Content.ReadFromJsonAsync<PostResponse>())!.Id;
        await (await factory.MemberAsync()).Client(factory).CritiqueAsync(postId);

        var status = (await author.GetFromJsonAsync<List<WorkStatusResponse>>("/works/mine/community-status"))!;

        var w = Assert.Single(status);
        Assert.True(w.Exhibited);
        var first = w.Versions.Single(v => v.VersionId == work.CurrentVersion.Id);
        var second = w.Versions.Single(v => v.VersionId == v2.CurrentVersion.Id);
        Assert.Equal((0, 0), (first.Posts, first.Critiques));
        Assert.Empty(first.Groups);
        Assert.Equal((1, 1), (second.Posts, second.Critiques));
        Assert.Equal([new PostedGroupResponse(group.Id, "Coastal Light")], second.Groups);
    }

    [Fact]
    public async Task Status_LeavesOutGroupsTheMemberLeft()
    {
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        var author = (await factory.MemberAsync()).Client(factory);
        await author.JoinAsync(group.Id);
        var work = await author.ShareWorkAsync();
        await author.PostAsJsonAsync($"/groups/{group.Id}/posts", new CreatePostRequest(work.Id, null, true, false));

        await author.DeleteAsync($"/groups/{group.Id}/memberships/me");
        var status = (await author.GetFromJsonAsync<List<WorkStatusResponse>>("/works/mine/community-status"))!;

        var version = Assert.Single(Assert.Single(status).Versions);
        Assert.Equal(1, version.Posts);
        Assert.Empty(version.Groups);
    }

    [Fact]
    public async Task Status_ShowsOnlyTheCallersWorks()
    {
        await (await factory.MemberAsync()).Client(factory).ShareWorkAsync();
        var client = (await factory.MemberAsync()).Client(factory);

        var status = await client.GetFromJsonAsync<List<WorkStatusResponse>>("/works/mine/community-status");

        Assert.Empty(status!);
    }
}
