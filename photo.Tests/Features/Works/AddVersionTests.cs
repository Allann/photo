using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.Posts;
using photo.Api.Features.Works;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Works;

[Collection(PhotoApiCollection.Name)]
public class AddVersionTests(PhotoApiFactory factory)
{
    [Fact]
    public async Task Owner_AddsVersion_WhichBecomesCurrent()
    {
        var member = await factory.MemberAsync();
        var client = member.Client(factory);
        var work = await client.ShareWorkAsync();

        var updated = await client.AddVersionAsync(work.Id, "pulled highlights back after feedback");

        Assert.Equal(2, updated.CurrentVersion.Number);
        Assert.Equal("pulled highlights back after feedback", updated.CurrentVersion.Note);
        Assert.NotEqual(work.CurrentVersion.MasterId, updated.CurrentVersion.MasterId);
    }

    [Fact]
    public async Task Studio_ListsVersionsInOrder_WithNotesAndExif()
    {
        var member = await factory.MemberAsync();
        var client = member.Client(factory);
        var work = await client.ShareWorkAsync();
        await client.AddVersionAsync(work.Id, "cooler white balance");
        await client.AddVersionAsync(work.Id, "cropped tighter");

        var reloaded = await client.GetFromJsonAsync<WorkResponse>($"/works/{work.Id}");

        Assert.Equal([1, 2, 3], reloaded!.Versions.Select(v => v.Number));
        Assert.Equal([null, "cooler white balance", "cropped tighter"], reloaded.Versions.Select(v => v.Note));
        Assert.Equal(3, reloaded.CurrentVersion.Number);
        Assert.All(reloaded.Versions, v => Assert.Equal("Canon", v.Exif.Make));
    }

    [Fact]
    public async Task Studio_ListShowsLatestVersionAsCurrent()
    {
        var member = await factory.MemberAsync();
        var client = member.Client(factory);
        var work = await client.ShareWorkAsync();
        await client.AddVersionAsync(work.Id);

        var mine = await client.GetFromJsonAsync<List<WorkResponse>>("/works/mine");

        var listed = mine!.Single(w => w.Id == work.Id);
        Assert.Equal(2, listed.CurrentVersion.Number);
        Assert.Equal(2, listed.Versions.Count);
    }

    [Fact]
    public async Task VersionNote_IsOptional()
    {
        var member = await factory.MemberAsync();
        var client = member.Client(factory);
        var work = await client.ShareWorkAsync();

        var updated = await client.AddVersionAsync(work.Id, "   ");

        Assert.Null(updated.CurrentVersion.Note);
    }

    [Fact]
    public async Task VersionNote_OverLimit_Returns400()
    {
        var member = await factory.MemberAsync();
        var client = member.Client(factory);
        var work = await client.ShareWorkAsync();

        var response = await client.PostAsync($"/works/{work.Id}/versions",
            TestImages.VersionForm(TestImages.JpegWithExif(), new string('x', 501)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task NonJpeg_Returns400_AndLeavesWorkUnchanged()
    {
        var member = await factory.MemberAsync();
        var client = member.Client(factory);
        var work = await client.ShareWorkAsync();

        var response = await client.PostAsync($"/works/{work.Id}/versions", TestImages.Form(TestImages.Png(), "shot.png"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var reloaded = await client.GetFromJsonAsync<WorkResponse>($"/works/{work.Id}");
        Assert.Single(reloaded!.Versions);
    }

    [Fact]
    public async Task OtherMember_CannotAddVersion()
    {
        var owner = await factory.MemberAsync();
        var other = await factory.MemberAsync();
        var work = await owner.Client(factory).ShareWorkAsync();

        var response = await other.Client(factory).PostAsync($"/works/{work.Id}/versions",
            TestImages.VersionForm(TestImages.JpegWithExif(), "not mine"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var reloaded = await owner.Client(factory).GetFromJsonAsync<WorkResponse>($"/works/{work.Id}");
        Assert.Single(reloaded!.Versions);
    }

    [Fact]
    public async Task Guest_CannotAddVersion()
    {
        var owner = await factory.MemberAsync();
        var work = await owner.Client(factory).ShareWorkAsync();

        var response = await factory.CreateClient().PostAsync($"/works/{work.Id}/versions",
            TestImages.VersionForm(TestImages.JpegWithExif()));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task MissingWork_Returns404()
    {
        var member = await factory.MemberAsync();

        var response = await member.Client(factory).PostAsync($"/works/{Guid.NewGuid()}/versions",
            TestImages.VersionForm(TestImages.JpegWithExif()));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Post_ShowsItsVersionNote()
    {
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        var member = await factory.MemberAsync();
        var client = member.Client(factory);
        await client.JoinAsync(group.Id);
        var work = await client.ShareWorkAsync();
        await client.AddVersionAsync(work.Id, "lifted the shadows");

        var response = await client.PostAsJsonAsync($"/groups/{group.Id}/posts", new CreatePostRequest(work.Id, null, false, false));

        var post = await response.Content.ReadFromJsonAsync<PostResponse>();
        Assert.Equal(2, post!.VersionNumber);
        Assert.Equal("lifted the shadows", post.VersionNote);
    }
}
