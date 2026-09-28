using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Groups;
using photo.Api.Features.Posts;
using photo.Api.Features.Works;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Works;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Works;

[Collection(PhotoApiCollection.Name)]
public class DeleteWorkTests(PhotoApiFactory factory)
{
    private async Task<(HttpClient Owner, GroupResponse Group)> OwnerInGroupAsync(string? groupName = null)
    {
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync(groupName);
        var owner = (await factory.MemberAsync()).Client(factory);
        await owner.JoinAsync(group.Id);
        return (owner, group);
    }

    private static async Task<PostResponse> PostAsync(HttpClient client, Guid groupId, Guid workId, Guid versionId)
    {
        var response = await client.PostAsJsonAsync($"/groups/{groupId}/posts", new CreatePostRequest(workId, versionId, true, true));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<PostResponse>())!;
    }

    private async Task CritiqueAsync(Guid postId, int critics)
    {
        for (var i = 0; i < critics; i++)
            Assert.Equal(HttpStatusCode.Created, (await (await factory.MemberAsync()).Client(factory).CritiqueAsync(postId)).StatusCode);
    }

    [Fact]
    public async Task VersionCost_ListsPostsPerGroup_AndCritiqueCounts()
    {
        var (owner, birders) = await OwnerInGroupAsync($"Brisbane Birders {Guid.NewGuid():N}"[..30]);
        var other = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        await owner.JoinAsync(other.Id);
        var work = await owner.ShareWorkAsync();
        var v1 = work.CurrentVersion.Id;
        var inBirders = await PostAsync(owner, birders.Id, work.Id, v1);
        await PostAsync(owner, other.Id, work.Id, v1);
        await CritiqueAsync(inBirders.Id, 3);
        await (await factory.MemberAsync()).Client(factory).PostAsync($"/posts/{inBirders.Id}/appreciation", null);

        var cost = await owner.GetFromJsonAsync<DeletionCostResponse>($"/works/{work.Id}/versions/{v1}/deletion-cost");

        Assert.Equal(2, cost!.Posts);
        Assert.Equal(3, cost.Critiques);
        Assert.Equal(1, cost.Appreciations);
        Assert.True(cost.DeletesWork);
        var birdersCost = cost.Groups.Single(g => g.GroupId == birders.Id);
        Assert.Equal((1, 3, birders.Name), (birdersCost.Posts, birdersCost.Critiques, birdersCost.GroupName));
        var otherCost = cost.Groups.Single(g => g.GroupId == other.Id);
        Assert.Equal((1, 0), (otherCost.Posts, otherCost.Critiques));
    }

    [Fact]
    public async Task WorkCost_CoversEveryVersion()
    {
        var (owner, group) = await OwnerInGroupAsync();
        var work = await owner.ShareWorkAsync();
        var original = await PostAsync(owner, group.Id, work.Id, work.CurrentVersion.Id);
        await CritiqueAsync(original.Id, 1);
        work = await owner.AddVersionAsync(work.Id);
        await PostAsync(owner, group.Id, work.Id, work.CurrentVersion.Id);

        var cost = await owner.GetFromJsonAsync<DeletionCostResponse>($"/works/{work.Id}/deletion-cost");

        Assert.Equal((2, 2, 1), (cost!.Versions, cost.Posts, cost.Critiques));
    }

    [Fact]
    public async Task DeletingVersion_RemovesItsPostsCritiquesAndAppreciation()
    {
        var (owner, group) = await OwnerInGroupAsync();
        var work = await owner.ShareWorkAsync();
        var v1 = work.CurrentVersion;
        var post = await PostAsync(owner, group.Id, work.Id, v1.Id);
        await CritiqueAsync(post.Id, 2);
        await (await factory.MemberAsync()).Client(factory).PostAsync($"/posts/{post.Id}/appreciation", null);
        await owner.AddVersionAsync(work.Id);

        var response = await owner.DeleteAsync($"/works/{work.Id}/versions/{v1.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/posts/{post.Id}")).StatusCode);
        await using var db = factory.CreateDbContext();
        var pid = new PostId(post.Id);
        Assert.False(await db.Critiques.AnyAsync(c => c.PostId == pid));
        Assert.False(await db.Appreciations.AnyAsync(a => a.PostId == pid));
        Assert.Contains(factory.Blobs.Deleted, b => b.Value == v1.MasterId);
        Assert.Contains(factory.Blobs.Deleted, b => b.Value == v1.ThumbnailId);
    }

    [Fact]
    public async Task DeletingCurrentVersion_MakesPreviousCurrent()
    {
        var (owner, _) = await OwnerInGroupAsync();
        var work = await owner.ShareWorkAsync();
        work = await owner.AddVersionAsync(work.Id, "second");

        var response = await owner.DeleteAsync($"/works/{work.Id}/versions/{work.CurrentVersion.Id}");

        var updated = await response.Content.ReadFromJsonAsync<WorkResponse>();
        Assert.Equal(1, updated!.CurrentVersion.Number);
        Assert.Single(updated.Versions);
    }

    [Fact]
    public async Task VersionNumbers_AreNeverReused()
    {
        var (owner, _) = await OwnerInGroupAsync();
        var work = await owner.ShareWorkAsync();
        work = await owner.AddVersionAsync(work.Id);
        await owner.DeleteAsync($"/works/{work.Id}/versions/{work.CurrentVersion.Id}");

        var next = await owner.AddVersionAsync(work.Id);

        Assert.Equal([1, 3], next.Versions.Select(v => v.Number));
    }

    [Fact]
    public async Task DeletingOnlyVersion_DeletesTheWork()
    {
        var (owner, _) = await OwnerInGroupAsync();
        var work = await owner.ShareWorkAsync();

        var response = await owner.DeleteAsync($"/works/{work.Id}/versions/{work.CurrentVersion.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/works/{work.Id}")).StatusCode);
    }

    [Fact]
    public async Task DeletingWork_RemovesEveryVersionAndPost()
    {
        var (owner, group) = await OwnerInGroupAsync();
        var work = await owner.ShareWorkAsync();
        var original = await PostAsync(owner, group.Id, work.Id, work.CurrentVersion.Id);
        work = await owner.AddVersionAsync(work.Id);
        var followUp = await PostAsync(owner, group.Id, work.Id, work.CurrentVersion.Id);

        var response = await owner.DeleteAsync($"/works/{work.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/works/{work.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/posts/{original.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/posts/{followUp.Id}")).StatusCode);
        await using var db = factory.CreateDbContext();
        Assert.False(await db.WorkVersions.AnyAsync(v => v.WorkId == new WorkId(work.Id)));
        Assert.All(work.Versions, v => Assert.Contains(factory.Blobs.Deleted, b => b.Value == v.MasterId));
    }

    [Fact]
    public async Task FollowUp_OfDeletedVersion_ShowsRemovedPlaceholder()
    {
        var (owner, group) = await OwnerInGroupAsync();
        var work = await owner.ShareWorkAsync();
        var v1 = work.CurrentVersion.Id;
        await PostAsync(owner, group.Id, work.Id, v1);
        work = await owner.AddVersionAsync(work.Id);
        var followUp = await PostAsync(owner, group.Id, work.Id, work.CurrentVersion.Id);

        await owner.DeleteAsync($"/works/{work.Id}/versions/{v1}");

        var thread = await owner.GetFromJsonAsync<FollowUpThreadResponse>($"/posts/{followUp.Id}/follow-ups");
        Assert.True(thread!.Posts[0] is { VersionNumber: 1, Removed: true });
        Assert.Equal(followUp.Id, thread.Posts[1].PostId);
    }

    [Fact]
    public async Task OtherMember_CannotDeleteOrSeeCost()
    {
        var (owner, _) = await OwnerInGroupAsync();
        var work = await owner.ShareWorkAsync();
        var other = (await factory.MemberAsync()).Client(factory);

        Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync($"/works/{work.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync($"/works/{work.Id}/versions/{work.CurrentVersion.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"/works/{work.Id}/deletion-cost")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().DeleteAsync($"/works/{work.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/works/{work.Id}")).StatusCode);
    }

    [Fact]
    public async Task DeletingVersionOfAnotherWork_Returns404()
    {
        var (owner, _) = await OwnerInGroupAsync();
        var first = await owner.ShareWorkAsync();
        var second = await owner.ShareWorkAsync();

        var response = await owner.DeleteAsync($"/works/{first.Id}/versions/{second.CurrentVersion.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
