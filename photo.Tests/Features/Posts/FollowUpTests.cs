using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.Groups;
using photo.Api.Features.Posts;
using photo.Api.Features.Works;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Posts;

[Collection(PhotoApiCollection.Name)]
public class FollowUpTests(PhotoApiFactory factory)
{
    private sealed record Thread(GroupResponse Group, TestMember Owner, HttpClient OwnerClient, WorkResponse Work, PostResponse Original);

    /// <summary>An owner who Posted Version 1 of a Work to a Group and then added Version 2 (not yet Posted).</summary>
    private async Task<Thread> OriginalPostAsync(bool ownerApproved = true)
    {
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        var owner = await factory.MemberAsync();
        var client = owner.Client(factory);
        await client.JoinAsync(group.Id);
        var work = await client.ShareWorkAsync("Lockyer Valley, first light");
        var original = await PostAsync(client, group.Id, work.Id, work.CurrentVersion.Id, ownerApproved);
        work = await client.AddVersionAsync(work.Id, "Pulled the highlights back after feedback");
        return new Thread(group, owner, client, work, original);
    }

    private static async Task<PostResponse> PostAsync(HttpClient client, Guid groupId, Guid workId, Guid versionId, bool ownerApproved = true)
    {
        var response = await client.PostAsJsonAsync($"/groups/{groupId}/posts", new CreatePostRequest(workId, versionId, ownerApproved, true));
        Assert.True(response.IsSuccessStatusCode, $"Post failed [{response.StatusCode}]: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<PostResponse>())!;
    }

    private static Task<PostResponse> FollowUpAsync(Thread t, bool ownerApproved = true) =>
        PostAsync(t.OwnerClient, t.Group.Id, t.Work.Id, t.Work.CurrentVersion.Id, ownerApproved);

    private async Task<HttpClient> FreeMemberInAsync(Guid groupId)
    {
        var client = (await factory.MemberAsync()).Client(factory);
        await client.JoinAsync(groupId);
        return client;
    }

    private async Task<HttpClient> PaidMemberAsync()
    {
        var admin = (await factory.SiteAdminAsync()).Client(factory);
        var member = await factory.MemberAsync();
        await admin.PutAsync($"/admin/members/{member.Id}/paid-tier", null);
        return member.Client(factory);
    }

    private static async Task<FollowUpThreadResponse> ThreadAsync(HttpClient client, Guid postId) =>
        (await client.GetFromJsonAsync<FollowUpThreadResponse>($"/posts/{postId}/follow-ups"))!;

    [Fact]
    public async Task PostingLaterVersion_CreatesFollowUp_LinkedBothWays()
    {
        var t = await OriginalPostAsync();

        var followUp = await FollowUpAsync(t);

        var fromOriginal = await ThreadAsync(t.OwnerClient, t.Original.Id);
        var fromFollowUp = await ThreadAsync(t.OwnerClient, followUp.Id);
        Assert.Equal([t.Original.Id, followUp.Id], fromOriginal.Posts.Select(p => p.PostId!.Value));
        Assert.Equal(fromOriginal.Posts.Select(p => p.PostId), fromFollowUp.Posts.Select(p => p.PostId));
        Assert.Equal([1, 2], fromFollowUp.Posts.Select(p => p.VersionNumber));
        Assert.Equal(followUp.Id, fromOriginal.LatestPostId);
        Assert.Equal("Pulled the highlights back after feedback", fromFollowUp.Posts[1].VersionNote);
    }

    [Fact]
    public async Task PostingSameVersionToSameGroupTwice_IsRejected()
    {
        var t = await OriginalPostAsync();

        var response = await t.OwnerClient.PostAsJsonAsync($"/groups/{t.Group.Id}/posts",
            new CreatePostRequest(t.Work.Id, t.Original.VersionId, true, false));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task PostingEarlierVersionAfterLaterOne_IsRejected()
    {
        var t = await OriginalPostAsync();
        await FollowUpAsync(t);
        await t.OwnerClient.DeleteAsync($"/posts/{t.Original.Id}");

        var response = await t.OwnerClient.PostAsJsonAsync($"/groups/{t.Group.Id}/posts",
            new CreatePostRequest(t.Work.Id, t.Original.VersionId, true, false));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SameVersion_CanBePostedToDifferentGroups()
    {
        var t = await OriginalPostAsync();
        var other = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        await t.OwnerClient.JoinAsync(other.Id);

        var post = await PostAsync(t.OwnerClient, other.Id, t.Work.Id, t.Original.VersionId);

        Assert.Single((await ThreadAsync(t.OwnerClient, post.Id)).Posts);
    }

    [Fact]
    public async Task FreeMember_CannotOpenEarlierPost_AndIsPointedAtTheLatest()
    {
        var t = await OriginalPostAsync();
        var followUp = await FollowUpAsync(t);
        var free = await FreeMemberInAsync(t.Group.Id);

        var earlier = await free.GetAsync($"/posts/{t.Original.Id}");
        var latest = await free.GetAsync($"/posts/{followUp.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, earlier.StatusCode);
        Assert.Equal(followUp.Id, (await earlier.Content.ReadFromJsonAsync<PaidTierRequiredResponse>())!.LatestPostId);
        Assert.Equal(HttpStatusCode.OK, latest.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await free.GetAsync($"/posts/{t.Original.Id}/critiques")).StatusCode);
    }

    [Fact]
    public async Task FreeMember_GroupListAndFeed_OmitEarlierPost()
    {
        var t = await OriginalPostAsync();
        var followUp = await FollowUpAsync(t);
        var free = await FreeMemberInAsync(t.Group.Id);

        var groupPosts = await free.GetFromJsonAsync<List<PostResponse>>($"/groups/{t.Group.Id}/posts");
        var feed = await free.GetFromJsonAsync<List<PostResponse>>("/posts/feed");

        Assert.Equal([followUp.Id], groupPosts!.Select(p => p.Id));
        Assert.Contains(feed!, p => p.Id == followUp.Id);
        Assert.DoesNotContain(feed!, p => p.Id == t.Original.Id);
    }

    [Fact]
    public async Task FreeMember_ThreadShowsGatedLinks_WithoutTheirContent()
    {
        var t = await OriginalPostAsync();
        var followUp = await FollowUpAsync(t);
        var free = await FreeMemberInAsync(t.Group.Id);

        var thread = await ThreadAsync(free, followUp.Id);

        Assert.False(thread.SeesProgression);
        var gated = thread.Posts[0];
        Assert.Equal(1, gated.VersionNumber);
        Assert.False(gated.CanOpen);
        Assert.Null(gated.ThumbnailId);
        Assert.True(thread.Posts[1].CanOpen);
    }

    [Fact]
    public async Task Critic_CanStillOpenEarlierPostTheyCritiqued()
    {
        var t = await OriginalPostAsync();
        var critic = await FreeMemberInAsync(t.Group.Id);
        Assert.Equal(HttpStatusCode.Created, (await critic.CritiqueAsync(t.Original.Id)).StatusCode);
        var followUp = await FollowUpAsync(t);

        var response = await critic.GetAsync($"/posts/{t.Original.Id}");
        var groupPosts = await critic.GetFromJsonAsync<List<PostResponse>>($"/groups/{t.Group.Id}/posts");
        var thread = await ThreadAsync(critic, t.Original.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([followUp.Id, t.Original.Id], groupPosts!.Select(p => p.Id));
        Assert.True(thread.Posts[0] is { CanOpen: true, CritiquedByViewer: true });
        Assert.Equal(followUp.Id, thread.LatestPostId);
    }

    [Fact]
    public async Task Guest_SeesOnlyLatestPost()
    {
        var t = await OriginalPostAsync();
        var followUp = await FollowUpAsync(t);
        var guest = factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/posts/{t.Original.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/posts/{followUp.Id}")).StatusCode);
        var groupPosts = await guest.GetFromJsonAsync<List<PostResponse>>($"/groups/{t.Group.Id}/posts");
        Assert.Equal([followUp.Id], groupPosts!.Select(p => p.Id));
        var thread = await ThreadAsync(guest, followUp.Id);
        Assert.False(thread.Posts[0].CanOpen);
    }

    [Fact]
    public async Task Guest_WhenFollowUpIsNotOwnerApproved_StillSeesApprovedOriginal()
    {
        var t = await OriginalPostAsync();
        var followUp = await FollowUpAsync(t, ownerApproved: false);
        var guest = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/posts/{t.Original.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/posts/{followUp.Id}")).StatusCode);
        var thread = await ThreadAsync(guest, t.Original.Id);
        Assert.Single(thread.Posts);
        Assert.Equal(t.Original.Id, thread.LatestPostId);
    }

    [Fact]
    public async Task Owner_OpensEveryPost_AndSeesProgression()
    {
        var t = await OriginalPostAsync();
        await FollowUpAsync(t);

        var response = await t.OwnerClient.GetAsync($"/posts/{t.Original.Id}");
        var thread = await ThreadAsync(t.OwnerClient, t.Original.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(thread.SeesProgression);
        Assert.All(thread.Posts, p => Assert.True(p.CanOpen));
    }

    [Fact]
    public async Task PaidMember_OpensEveryPost_AndSeesProgression()
    {
        var t = await OriginalPostAsync();
        var followUp = await FollowUpAsync(t);
        var paid = await PaidMemberAsync();

        var response = await paid.GetAsync($"/posts/{t.Original.Id}");
        var groupPosts = await paid.GetFromJsonAsync<List<PostResponse>>($"/groups/{t.Group.Id}/posts");
        var thread = await ThreadAsync(paid, followUp.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, groupPosts!.Count);
        Assert.True(thread.SeesProgression);
        Assert.All(thread.Posts, p => Assert.NotNull(p.ThumbnailId));
    }

    [Fact]
    public async Task Thread_CarriesEachPostsScores_ForTheProgression()
    {
        var t = await OriginalPostAsync();
        await (await FreeMemberInAsync(t.Group.Id)).CritiqueAsync(t.Original.Id, c => c == "exposure" ? 4 : 6);
        var followUp = await FollowUpAsync(t);
        await (await FreeMemberInAsync(t.Group.Id)).CritiqueAsync(followUp.Id, c => c == "exposure" ? 8 : 6);

        var paidView = await ThreadAsync(await PaidMemberAsync(), followUp.Id);
        var freeView = await ThreadAsync(await FreeMemberInAsync(t.Group.Id), followUp.Id);

        Assert.Equal([4.0, 8.0], paidView.Posts.Select(p => p.Scores!.Single(s => s.Criterion == "exposure").Mean));
        Assert.Equal([1, 1], paidView.Posts.Select(p => p.CritiqueCount!.Value));
        Assert.All(paidView.Posts, p => Assert.NotNull(p.MasterId));
        Assert.Null(freeView.Posts[0].Scores);
        Assert.Null(freeView.Posts[0].MasterId);
    }

    [Fact]
    public async Task DeletedEarlierPost_ShowsAsRemovedByOwner()
    {
        var t = await OriginalPostAsync();
        var followUp = await FollowUpAsync(t);

        await t.OwnerClient.DeleteAsync($"/posts/{t.Original.Id}");

        var thread = await ThreadAsync(await PaidMemberAsync(), followUp.Id);
        Assert.Equal(2, thread.Posts.Count);
        Assert.True(thread.Posts[0] is { VersionNumber: 1, Removed: true, PostId: null, CanOpen: false });
        Assert.Equal(followUp.Id, thread.LatestPostId);
    }

    [Fact]
    public async Task SinglePost_IsNotAFollowUp_AndOpensForEveryone()
    {
        var t = await OriginalPostAsync();
        var free = await FreeMemberInAsync(t.Group.Id);

        Assert.Equal(HttpStatusCode.OK, (await free.GetAsync($"/posts/{t.Original.Id}")).StatusCode);
        Assert.Single((await ThreadAsync(free, t.Original.Id)).Posts);
    }
}
