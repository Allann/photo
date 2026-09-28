using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.Groups;
using photo.Api.Features.Posts;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.ImageIngest;
using photo.Domain.Features.Posts;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Works;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Posts;

[Collection(PhotoApiCollection.Name)]
public class AppreciationTests(PhotoApiFactory factory)
{
    private async Task<(GroupResponse Group, PostResponse Post)> PostInGroupAsync(bool ownerApproved = true)
    {
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        var author = (await factory.MemberAsync()).Client(factory);
        await author.JoinAsync(group.Id);
        var work = await author.ShareWorkAsync();
        var response = await author.PostAsJsonAsync($"/groups/{group.Id}/posts", new CreatePostRequest(work.Id, null, ownerApproved, false));
        return (group, (await response.Content.ReadFromJsonAsync<PostResponse>())!);
    }

    [Fact]
    public async Task Member_GivesAppreciation_CountIncreases()
    {
        var (_, post) = await PostInGroupAsync();
        var member = (await factory.MemberAsync()).Client(factory);

        var response = await member.PostAsync($"/posts/{post.Id}/appreciation", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var reloaded = await member.GetFromJsonAsync<PostResponse>($"/posts/{post.Id}");
        Assert.Equal(1, reloaded!.AppreciationCount);
        Assert.True(reloaded.AppreciatedByViewer);
    }

    [Fact]
    public async Task GivingTwice_IsIdempotent()
    {
        var (_, post) = await PostInGroupAsync();
        var member = (await factory.MemberAsync()).Client(factory);

        await member.PostAsync($"/posts/{post.Id}/appreciation", null);
        var second = await member.PostAsync($"/posts/{post.Id}/appreciation", null);

        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);
        var reloaded = await member.GetFromJsonAsync<PostResponse>($"/posts/{post.Id}");
        Assert.Equal(1, reloaded!.AppreciationCount);
    }

    [Fact]
    public async Task Count_ReflectsEachMember()
    {
        var (group, post) = await PostInGroupAsync();
        var first = (await factory.MemberAsync()).Client(factory);
        var second = (await factory.MemberAsync()).Client(factory);

        await first.PostAsync($"/posts/{post.Id}/appreciation", null);
        await second.PostAsync($"/posts/{post.Id}/appreciation", null);

        var listed = await factory.CreateClient().GetFromJsonAsync<List<PostResponse>>($"/groups/{group.Id}/posts");
        var guestView = listed!.Single(p => p.Id == post.Id);
        Assert.Equal(2, guestView.AppreciationCount);
        Assert.False(guestView.AppreciatedByViewer);
    }

    [Fact]
    public async Task Member_RevokesOwnAppreciation()
    {
        var (_, post) = await PostInGroupAsync();
        var member = (await factory.MemberAsync()).Client(factory);
        var other = (await factory.MemberAsync()).Client(factory);
        await member.PostAsync($"/posts/{post.Id}/appreciation", null);
        await other.PostAsync($"/posts/{post.Id}/appreciation", null);

        var response = await member.DeleteAsync($"/posts/{post.Id}/appreciation");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var reloaded = await member.GetFromJsonAsync<PostResponse>($"/posts/{post.Id}");
        Assert.Equal(1, reloaded!.AppreciationCount);
        Assert.False(reloaded.AppreciatedByViewer);
    }

    [Fact]
    public async Task RevokingWithoutGiving_IsNoOp()
    {
        var (_, post) = await PostInGroupAsync();
        var member = (await factory.MemberAsync()).Client(factory);

        var response = await member.DeleteAsync($"/posts/{post.Id}/appreciation");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Guest_CannotGiveAppreciation()
    {
        var (_, post) = await PostInGroupAsync();

        var response = await factory.CreateClient().PostAsync($"/posts/{post.Id}/appreciation", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task MissingPost_Returns404()
    {
        var member = (await factory.MemberAsync()).Client(factory);

        var response = await member.PostAsync($"/posts/{Guid.NewGuid()}/appreciation", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public void Give_InArchivedGroup_IsRejected()
    {
        var owner = new MemberId(Guid.NewGuid());
        var now = new UtcTimestamp(DateTime.UtcNow);
        var active = ActiveGroup.Create(new GroupName("Archived Birders"), owner, now);
        var work = Work.Share(owner, new IngestResult(new BlobId("m.jpg"), new BlobId("t.jpg"), ExifSummary.Empty), null, now);
        var post = Post.Create(work, work.CurrentVersion.Id, active, owner, true, false, now, []);
        var archived = active.MarkDormant(new DateOnly(2026, 1, 1)).Archive(owner, now);

        Assert.Throws<InvalidOperationException>(() => Appreciation.Give(post, archived, new MemberId(Guid.NewGuid()), now));
    }
}
