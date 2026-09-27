using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.Auth;
using photo.Api.Features.MemberGallery;
using photo.Api.Features.Posts;
using photo.Api.Features.Works;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.MemberGallery;

[Collection(PhotoApiCollection.Name)]
public class GalleryEndpointTests(PhotoApiFactory factory)
{
    private static async Task ExhibitAsync(HttpClient owner, Guid workId)
    {
        var response = await owner.PutAsync($"/works/{workId}/exhibited", null);
        Assert.True(response.IsSuccessStatusCode, $"Exhibit failed [{response.StatusCode}]: {await response.Content.ReadAsStringAsync()}");
    }

    [Fact]
    public async Task Gallery_ReturnsOnlyExhibitedWorks_WhetherOrNotPosted()
    {
        var member = await factory.MemberAsync();
        var client = member.Client(factory);
        var exhibitedNeverPosted = await client.ShareWorkAsync("Never Posted anywhere");
        var hidden = await client.ShareWorkAsync();
        await ExhibitAsync(client, exhibitedNeverPosted.Id);

        var gallery = await factory.CreateClient().GetFromJsonAsync<GalleryResponse>($"/members/{member.Id}/gallery");

        Assert.Equal(1, gallery!.ExhibitedCount);
        var work = Assert.Single(gallery.Works);
        Assert.Equal(exhibitedNeverPosted.Id, work.WorkId);
        Assert.DoesNotContain(gallery.Works, w => w.WorkId == hidden.Id);
        Assert.Equal("Never Posted anywhere", work.ShootingContext);
        Assert.Equal("Canon", work.Exif.Make);
    }

    [Fact]
    public async Task Gallery_FollowsTheOwnersOrder()
    {
        var member = await factory.MemberAsync();
        var client = member.Client(factory);
        var a = await client.ShareWorkAsync();
        var b = await client.ShareWorkAsync();
        var c = await client.ShareWorkAsync();
        foreach (var w in new[] { a, b, c }) await ExhibitAsync(client, w.Id);

        var reorder = await client.PutAsJsonAsync("/members/me/gallery/order", new GalleryOrderRequest([c.Id, a.Id, b.Id]));

        Assert.Equal(HttpStatusCode.NoContent, reorder.StatusCode);
        var gallery = await client.GetFromJsonAsync<GalleryResponse>($"/members/{member.Id}/gallery");
        Assert.Equal([c.Id, a.Id, b.Id], gallery!.Works.Select(w => w.WorkId));
    }

    [Fact]
    public async Task Reorder_MustListExactlyTheExhibitedWorks()
    {
        var client = (await factory.MemberAsync()).Client(factory);
        var a = await client.ShareWorkAsync();
        var notExhibited = await client.ShareWorkAsync();
        await ExhibitAsync(client, a.Id);

        var response = await client.PutAsJsonAsync("/members/me/gallery/order", new GalleryOrderRequest([a.Id, notExhibited.Id]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Gallery_IsPaginated()
    {
        var member = await factory.MemberAsync();
        var client = member.Client(factory);
        for (var i = 0; i < 3; i++) await ExhibitAsync(client, (await client.ShareWorkAsync()).Id);

        var page2 = await client.GetFromJsonAsync<GalleryResponse>($"/members/{member.Id}/gallery?page=2&pageSize=2");

        Assert.Equal(3, page2!.ExhibitedCount);
        Assert.Single(page2.Works);
        Assert.Equal(3, page2.Works[0].Position);
    }

    [Fact]
    public async Task FreeTier_EleventhExhibit_IsRejected()
    {
        var member = await factory.MemberAsync();
        var client = member.Client(factory);
        for (var i = 0; i < 10; i++) await ExhibitAsync(client, (await client.ShareWorkAsync()).Id);
        var eleventh = await client.ShareWorkAsync();

        var response = await client.PutAsync($"/works/{eleventh.Id}/exhibited", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var me = await client.GetFromJsonAsync<MemberProfileResponse>("/members/me");
        Assert.Equal(10, me!.ExhibitLimit);
    }

    [Fact]
    public async Task PaidTier_HasNoExhibitLimit()
    {
        var admin = await factory.SiteAdminAsync();
        var member = await factory.MemberAsync();
        await admin.Client(factory).PutAsync($"/admin/members/{member.Id}/paid-tier", null);
        var client = member.Client(factory);

        for (var i = 0; i < 11; i++) await ExhibitAsync(client, (await client.ShareWorkAsync()).Id);

        var gallery = await client.GetFromJsonAsync<GalleryResponse>($"/members/{member.Id}/gallery");
        Assert.Equal(11, gallery!.ExhibitedCount);
        Assert.Null((await client.GetFromJsonAsync<MemberProfileResponse>("/members/me"))!.ExhibitLimit);
    }

    [Fact]
    public async Task Unexhibit_RemovesFromGallery_AndFreesASlot()
    {
        var member = await factory.MemberAsync();
        var client = member.Client(factory);
        var work = await client.ShareWorkAsync();
        await ExhibitAsync(client, work.Id);

        var response = await client.DeleteAsync($"/works/{work.Id}/exhibited");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False((await response.Content.ReadFromJsonAsync<WorkResponse>())!.Exhibited);
        var gallery = await client.GetFromJsonAsync<GalleryResponse>($"/members/{member.Id}/gallery");
        Assert.Empty(gallery!.Works);
    }

    [Fact]
    public async Task OtherMember_CannotExhibitSomeoneElsesWork()
    {
        var work = await (await factory.MemberAsync()).Client(factory).ShareWorkAsync();

        var response = await (await factory.MemberAsync()).Client(factory).PutAsync($"/works/{work.Id}/exhibited", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Guest_SeesThumbnail_SignedInMember_SeesFullResolution()
    {
        var owner = await factory.MemberAsync();
        var ownerClient = owner.Client(factory);
        var work = await ownerClient.ShareWorkAsync();
        await ExhibitAsync(ownerClient, work.Id);
        var guest = factory.CreateClient();
        var viewer = (await factory.MemberAsync()).Client(factory);

        var guestItem = (await guest.GetFromJsonAsync<GalleryResponse>($"/members/{owner.Id}/gallery"))!.Works.Single();
        var memberItem = (await viewer.GetFromJsonAsync<GalleryResponse>($"/members/{owner.Id}/gallery"))!.Works.Single();

        Assert.Equal(work.CurrentVersion.ThumbnailId, guestItem.ImageId);
        Assert.Equal(work.CurrentVersion.MasterId, memberItem.ImageId);
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/images/{guestItem.ImageId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/images/{work.CurrentVersion.MasterId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"/images/{memberItem.ImageId}")).StatusCode);
    }

    [Fact]
    public async Task Guest_LosesImageAccess_WhenWorkIsUnexhibited()
    {
        var owner = await factory.MemberAsync();
        var client = owner.Client(factory);
        var work = await client.ShareWorkAsync();
        await ExhibitAsync(client, work.Id);
        await client.DeleteAsync($"/works/{work.Id}/exhibited");

        var response = await factory.CreateClient().GetAsync($"/images/{work.CurrentVersion.ThumbnailId}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Gallery_UnknownMember_Returns404()
    {
        var response = await factory.CreateClient().GetAsync($"/members/{Guid.NewGuid()}/gallery");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
