using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Groups;
using photo.Api.Features.Posts;
using photo.Api.Features.Works;
using photo.Domain.Features.ImageIngest;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Works;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Posts;

[Collection(PhotoApiCollection.Name)]
public class PostEndpointTests(PhotoApiFactory factory)
{
    private async Task<(GroupResponse Group, TestMember Owner, HttpClient Client, WorkResponse Work)> MemberWithWorkInGroupAsync()
    {
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        var owner = await factory.MemberAsync();
        var client = owner.Client(factory);
        await client.JoinAsync(group.Id);
        var work = await client.ShareWorkAsync("Low tide, overcast");
        return (group, owner, client, work);
    }

    private static async Task<PostResponse> PostAsync(HttpClient client, Guid groupId, Guid workId,
        bool ownerApproved = false, bool critiqueRequested = false, Guid? versionId = null)
    {
        var response = await client.PostAsJsonAsync($"/groups/{groupId}/posts",
            new CreatePostRequest(workId, versionId, ownerApproved, critiqueRequested));
        Assert.True(response.IsSuccessStatusCode, $"Post failed [{response.StatusCode}]: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<PostResponse>())!;
    }

    [Fact]
    public async Task Member_PostsOwnWork_ToJoinedGroup()
    {
        var (group, owner, client, work) = await MemberWithWorkInGroupAsync();

        var post = await PostAsync(client, group.Id, work.Id, ownerApproved: true, critiqueRequested: true);

        Assert.Equal(group.Id, post.GroupId);
        Assert.Equal(owner.Id, post.MemberId);
        Assert.Equal(work.CurrentVersion.Id, post.VersionId);
        Assert.True(post.OwnerApproved);
        Assert.True(post.CritiqueRequested);
        Assert.Equal("Low tide, overcast", post.ShootingContext);
        Assert.Equal("Canon", post.Exif.Make);

        var studio = await client.GetFromJsonAsync<WorkResponse>($"/works/{work.Id}");
        Assert.Equal(1, studio!.PostCount);
    }

    [Fact]
    public async Task NonMember_CannotPost_Returns403()
    {
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        var client = (await factory.MemberAsync()).Client(factory);
        var work = await client.ShareWorkAsync();

        var response = await client.PostAsJsonAsync($"/groups/{group.Id}/posts", new CreatePostRequest(work.Id, null, false, false));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Member_CannotPostSomeoneElsesWork()
    {
        var (group, _, _, work) = await MemberWithWorkInGroupAsync();
        var other = (await factory.MemberAsync()).Client(factory);
        await other.JoinAsync(group.Id);

        var response = await other.PostAsJsonAsync($"/groups/{group.Id}/posts", new CreatePostRequest(work.Id, null, false, false));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Post_KeepsItsVersion_WhenALaterVersionIsAdded()
    {
        var (group, _, client, work) = await MemberWithWorkInGroupAsync();
        var post = await PostAsync(client, group.Id, work.Id);

        await using (var db = factory.CreateDbContext())
        {
            var stored = await db.Works.SingleAsync(w => w.Id == new WorkId(work.Id));
            stored.AddVersion(new IngestResult(new BlobId($"v2/{Guid.NewGuid()}-master.jpg"), new BlobId($"v2/{Guid.NewGuid()}-thumb.jpg"), ExifSummary.Empty),
                new UtcTimestamp(DateTime.UtcNow));
            await db.SaveChangesAsync();
        }

        var reloaded = await client.GetFromJsonAsync<PostResponse>($"/posts/{post.Id}");
        Assert.Equal(work.CurrentVersion.Id, reloaded!.VersionId);
        Assert.Equal(1, reloaded.VersionNumber);
        Assert.Equal(work.CurrentVersion.MasterId, reloaded.MasterId);

        var studio = await client.GetFromJsonAsync<WorkResponse>($"/works/{work.Id}");
        Assert.Equal(2, studio!.CurrentVersion.Number);
    }

    [Fact]
    public async Task Post_UnknownVersion_Returns400()
    {
        var (group, _, client, work) = await MemberWithWorkInGroupAsync();

        var response = await client.PostAsJsonAsync($"/groups/{group.Id}/posts", new CreatePostRequest(work.Id, Guid.NewGuid(), false, false));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Post_ToDormantGroup_Returns400()
    {
        var (group, _, client, work) = await MemberWithWorkInGroupAsync();
        await using (var db = factory.CreateDbContext())
        {
            await db.Database.ExecuteSqlAsync(
                $"UPDATE photo_group SET status_code = 'dormant', dormant_since = CURRENT_DATE WHERE id = {group.Id}");
        }

        var response = await client.PostAsJsonAsync($"/groups/{group.Id}/posts", new CreatePostRequest(work.Id, null, false, false));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GroupPosts_GuestSeesOnlyOwnerApproved_MemberSeesAll()
    {
        var (group, _, client, work) = await MemberWithWorkInGroupAsync();
        var approved = await PostAsync(client, group.Id, work.Id, ownerApproved: true);
        var membersOnly = await PostAsync(client, group.Id, work.Id, ownerApproved: false);

        var guestView = await factory.CreateClient().GetFromJsonAsync<List<PostResponse>>($"/groups/{group.Id}/posts");
        var memberView = await (await factory.MemberAsync()).Client(factory).GetFromJsonAsync<List<PostResponse>>($"/groups/{group.Id}/posts");

        Assert.Equal([approved.Id], guestView!.Select(p => p.Id));
        Assert.Equal([membersOnly.Id, approved.Id], memberView!.Select(p => p.Id));
    }

    [Fact]
    public async Task SinglePost_GuestGets404WithoutOwnerApproval()
    {
        var (group, _, client, work) = await MemberWithWorkInGroupAsync();
        var hidden = await PostAsync(client, group.Id, work.Id, ownerApproved: false);
        var shown = await PostAsync(client, group.Id, work.Id, ownerApproved: true);
        var guest = factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/posts/{hidden.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/posts/{shown.Id}")).StatusCode);
    }

    [Fact]
    public async Task GuestImage_ThumbnailOfOwnerApprovedPost_ButNeverMaster()
    {
        var (group, _, client, work) = await MemberWithWorkInGroupAsync();
        await PostAsync(client, group.Id, work.Id, ownerApproved: true);
        var guest = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/images/{work.CurrentVersion.ThumbnailId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/images/{work.CurrentVersion.MasterId}")).StatusCode);
    }

    [Fact]
    public async Task Feed_ContainsPostsFromJoinedGroupsOnly()
    {
        var admin = (await factory.SiteAdminAsync()).Client(factory);
        var joinedGroup = await admin.CreateGroupAsync();
        var otherGroup = await admin.CreateGroupAsync();
        var poster = (await factory.MemberAsync()).Client(factory);
        await poster.JoinAsync(joinedGroup.Id);
        await poster.JoinAsync(otherGroup.Id);
        var work = await poster.ShareWorkAsync();
        var inJoined = await PostAsync(poster, joinedGroup.Id, work.Id);
        var inOther = await PostAsync(poster, otherGroup.Id, work.Id);
        var reader = (await factory.MemberAsync()).Client(factory);
        await reader.JoinAsync(joinedGroup.Id);

        var feed = await reader.GetFromJsonAsync<List<PostResponse>>("/posts/feed");

        Assert.Contains(feed!, p => p.Id == inJoined.Id);
        Assert.DoesNotContain(feed!, p => p.Id == inOther.Id);
    }

    [Fact]
    public async Task Owner_DeletesPost_WorkAndVersionsRemain()
    {
        var (group, _, client, work) = await MemberWithWorkInGroupAsync();
        var post = await PostAsync(client, group.Id, work.Id);

        var delete = await client.DeleteAsync($"/posts/{post.Id}");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/posts/{post.Id}")).StatusCode);
        var studio = await client.GetFromJsonAsync<WorkResponse>($"/works/{work.Id}");
        Assert.Single(studio!.Versions);
        Assert.Equal(0, studio.PostCount);
    }

    [Fact]
    public async Task OtherMember_CannotDeletePost()
    {
        var (group, _, client, work) = await MemberWithWorkInGroupAsync();
        var post = await PostAsync(client, group.Id, work.Id);

        var response = await (await factory.MemberAsync()).Client(factory).DeleteAsync($"/posts/{post.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GroupAdmin_RemovesAnyPostFromTheirGroup()
    {
        var (group, _, client, work) = await MemberWithWorkInGroupAsync();
        var post = await PostAsync(client, group.Id, work.Id);
        var groupAdmin = (await factory.GroupAdminAsync()).Client(factory);
        await groupAdmin.JoinAsync(group.Id);

        var response = await groupAdmin.DeleteAsync($"/admin/groups/{group.Id}/posts/{post.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/posts/{post.Id}")).StatusCode);
    }

    [Fact]
    public async Task GroupAdmin_OfAnotherGroup_CannotRemovePost()
    {
        var (group, _, client, work) = await MemberWithWorkInGroupAsync();
        var post = await PostAsync(client, group.Id, work.Id);
        var groupAdmin = (await factory.GroupAdminAsync()).Client(factory);

        var response = await groupAdmin.DeleteAsync($"/admin/groups/{group.Id}/posts/{post.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task PlainMember_CannotUseAdminRemove()
    {
        var (group, _, client, work) = await MemberWithWorkInGroupAsync();
        var post = await PostAsync(client, group.Id, work.Id);

        var response = await client.DeleteAsync($"/admin/groups/{group.Id}/posts/{post.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
