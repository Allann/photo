using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.ImageServing;
using photo.Api.Features.Posts;
using photo.Api.Features.Works;
using photo.Tests.Fixtures;
using SixLabors.ImageSharp;
using Xunit;

namespace photo.Tests.Features.ImageServing;

[Collection(PhotoApiCollection.Name)]
public class ImageServingTests(PhotoApiFactory factory)
{
    private async Task<(TestMember Owner, HttpClient Client, WorkResponse Work)> LargeWorkAsync(bool paid = false)
    {
        var owner = await factory.MemberAsync();
        if (paid) await (await factory.SiteAdminAsync()).Client(factory).PutAsync($"/admin/members/{owner.Id}/paid-tier", null);
        var client = owner.Client(factory);
        var response = await client.PostAsync("/works", TestImages.Form(TestImages.LargeJpeg()));
        return (owner, client, (await response.Content.ReadFromJsonAsync<WorkResponse>())!);
    }

    private async Task PostAsync(HttpClient client, Guid workId, bool ownerApproved)
    {
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        await client.JoinAsync(group.Id);
        var response = await client.PostAsJsonAsync($"/groups/{group.Id}/posts", new CreatePostRequest(workId, null, ownerApproved, false));
        Assert.True(response.IsSuccessStatusCode);
    }

    private static async Task<(HttpStatusCode Status, string? Tier, int LongEdge)> FetchAsync(HttpClient client, string path)
    {
        var response = await client.GetAsync(path);
        if (!response.IsSuccessStatusCode) return (response.StatusCode, null, 0);
        var info = Image.Identify(await response.Content.ReadAsByteArrayAsync());
        var tier = response.Headers.TryGetValues(ImageEndpoints.TierHeader, out var values) ? values.Single() : null;
        return (response.StatusCode, tier, Math.Max(info.Width, info.Height));
    }

    [Fact]
    public async Task Guest_CannotSeeAnImageThatIsNeitherOwnerApprovedNorExhibited()
    {
        var (_, client, work) = await LargeWorkAsync();
        await PostAsync(client, work.Id, ownerApproved: false);

        var (status, _, _) = await FetchAsync(factory.CreateClient(), $"/images/{work.CurrentVersion.ThumbnailId}");

        Assert.Equal(HttpStatusCode.NotFound, status);
    }

    [Fact]
    public async Task Guest_GetsTheWatermarkedThumbnail_OfAnOwnerApprovedPost_AndNeverTheMaster()
    {
        var (owner, client, work) = await LargeWorkAsync();
        await PostAsync(client, work.Id, ownerApproved: true);
        var guest = factory.CreateClient();

        var thumbnail = await FetchAsync(guest, $"/images/{work.CurrentVersion.ThumbnailId}");
        var master = await FetchAsync(guest, $"/images/{work.CurrentVersion.MasterId}");
        var galleryMaster = await FetchAsync(guest, $"/images/{work.CurrentVersion.MasterId}?context=gallery");

        Assert.Equal((HttpStatusCode.OK, "thumbnail"), (thumbnail.Status, thumbnail.Tier));
        Assert.Equal(HttpStatusCode.NotFound, master.Status);
        Assert.Equal(HttpStatusCode.NotFound, galleryMaster.Status);
        Assert.Contains(owner.Alias, factory.Renderer.LastWatermark);
    }

    [Fact]
    public async Task Guest_GetsMedium_InAPaidTierMembersGallery()
    {
        var (_, client, work) = await LargeWorkAsync(paid: true);
        await client.PutAsync($"/works/{work.Id}/exhibited", null);

        var (status, tier, longEdge) = await FetchAsync(factory.CreateClient(), $"/images/{work.CurrentVersion.MasterId}?context=gallery");

        Assert.Equal((HttpStatusCode.OK, "medium"), (status, tier));
        Assert.Equal(1600, longEdge);
    }

    [Fact]
    public async Task Guest_GetsOnlyTheThumbnail_InAFreeTierMembersGallery()
    {
        var (_, client, work) = await LargeWorkAsync();
        await client.PutAsync($"/works/{work.Id}/exhibited", null);
        var guest = factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await FetchAsync(guest, $"/images/{work.CurrentVersion.MasterId}?context=gallery")).Status);
        Assert.Equal("thumbnail", (await FetchAsync(guest, $"/images/{work.CurrentVersion.ThumbnailId}?context=gallery")).Tier);
    }

    [Fact]
    public async Task Member_GetsMedium_DerivedFromTheMaster()
    {
        var (_, client, work) = await LargeWorkAsync();
        await PostAsync(client, work.Id, ownerApproved: false);
        var member = (await factory.MemberAsync()).Client(factory);

        var (status, tier, longEdge) = await FetchAsync(member, $"/images/{work.CurrentVersion.MasterId}");

        Assert.Equal((HttpStatusCode.OK, "medium", 1600), (status, tier, longEdge));
    }

    [Fact]
    public async Task Member_GetsFullResolution_InAMemberGallery()
    {
        var (_, client, work) = await LargeWorkAsync();
        await client.PutAsync($"/works/{work.Id}/exhibited", null);
        var member = (await factory.MemberAsync()).Client(factory);

        var (status, tier, longEdge) = await FetchAsync(member, $"/images/{work.CurrentVersion.MasterId}?context=gallery");

        Assert.Equal((HttpStatusCode.OK, "full", 2400), (status, tier, longEdge));
    }

    [Fact]
    public async Task GalleryContext_GivesFullResolution_OnlyForTheExhibitedCurrentVersion()
    {
        var (_, client, work) = await LargeWorkAsync();
        await PostAsync(client, work.Id, ownerApproved: true);
        var member = (await factory.MemberAsync()).Client(factory);

        var (_, tier, _) = await FetchAsync(member, $"/images/{work.CurrentVersion.MasterId}?context=gallery");

        Assert.Equal("medium", tier);
    }

    [Fact]
    public async Task Member_CannotSeeAnotherMembersUnpostedWork_ButTheOwnerCan()
    {
        var (_, client, work) = await LargeWorkAsync();
        var member = (await factory.MemberAsync()).Client(factory);

        Assert.Equal(HttpStatusCode.NotFound, (await FetchAsync(member, $"/images/{work.CurrentVersion.MasterId}")).Status);
        Assert.Equal(HttpStatusCode.OK, (await FetchAsync(client, $"/images/{work.CurrentVersion.MasterId}")).Status);
    }

    [Fact]
    public async Task Watermark_CarriesOwnerAliasSiteUrlAndServeDate()
    {
        var (owner, client, work) = await LargeWorkAsync();

        await client.GetAsync($"/images/{work.CurrentVersion.MasterId}");

        var watermark = factory.Renderer.LastWatermark!;
        Assert.Contains(owner.Alias, watermark);
        Assert.Contains("talovyn.com", watermark);
        Assert.Contains(DateTime.UtcNow.ToString("yyyy-MM-dd"), watermark);
    }

    [Fact]
    public async Task ServedImagesAreWatermarked_WhileStoredFilesAreNot()
    {
        var (_, client, work) = await LargeWorkAsync();
        var stored = factory.Blobs.Uploads.Single(u => u.Id.Value == work.CurrentVersion.ThumbnailId).Content.ToArray();

        var served = await client.GetByteArrayAsync($"/images/{work.CurrentVersion.ThumbnailId}");

        Assert.Equal(stored, factory.Blobs.Uploads.Single(u => u.Id.Value == work.CurrentVersion.ThumbnailId).Content);
        using var storedImage = Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(stored);
        using var servedImage = Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(served);
        // The plain-colour test image has uniform pixels; the watermark sits in the bottom-right corner.
        var corner = Enumerable.Range(servedImage.Width - 60, 60)
            .SelectMany(x => Enumerable.Range(servedImage.Height - 20, 20).Select(y => (x, y)));
        Assert.Contains(corner, p => Distance(servedImage[p.x, p.y], storedImage[p.x, p.y]) > 60);
    }

    [Fact]
    public async Task EarlierVersionOfAFollowUp_IsHiddenFromFreeTierMembers()
    {
        var owner = (await factory.MemberAsync()).Client(factory);
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        await owner.JoinAsync(group.Id);
        var work = await owner.ShareWorkAsync();
        var v1 = work.CurrentVersion;
        await owner.PostAsJsonAsync($"/groups/{group.Id}/posts", new CreatePostRequest(work.Id, null, true, false));
        work = await owner.AddVersionAsync(work.Id);
        await owner.PostAsJsonAsync($"/groups/{group.Id}/posts", new CreatePostRequest(work.Id, null, true, false));
        var member = (await factory.MemberAsync()).Client(factory);

        Assert.Equal(HttpStatusCode.NotFound, (await FetchAsync(member, $"/images/{v1.MasterId}")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await FetchAsync(factory.CreateClient(), $"/images/{v1.ThumbnailId}")).Status);
        Assert.Equal(HttpStatusCode.OK, (await FetchAsync(member, $"/images/{work.CurrentVersion.MasterId}")).Status);
    }

    private static int Distance(SixLabors.ImageSharp.PixelFormats.Rgba32 a, SixLabors.ImageSharp.PixelFormats.Rgba32 b) =>
        Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
}
