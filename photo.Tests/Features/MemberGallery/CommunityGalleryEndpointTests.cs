using System.Net.Http.Json;
using photo.Api.Features.MemberGallery;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.MemberGallery;

[Collection(PhotoApiCollection.Name)]
public class CommunityGalleryEndpointTests(PhotoApiFactory factory)
{
    [Fact]
    public async Task Recent_ReturnsOnlyExhibitedWorks_WithMemberCredit_AndThumbnails()
    {
        var owner = await factory.MemberAsync();
        var client = owner.Client(factory);
        var exhibited = await client.ShareWorkAsync();
        var privateWork = await client.ShareWorkAsync();
        await client.PutAsync($"/works/{exhibited.Id}/exhibited", null);

        var gallery = await factory.CreateClient().GetFromJsonAsync<CommunityGalleryResponse>("/gallery/recent");

        var work = Assert.Single(gallery!.Works, item => item.WorkId == exhibited.Id);
        Assert.Equal(owner.Id, work.MemberId);
        Assert.Equal(exhibited.Id, work.WorkId);
        Assert.Equal(exhibited.CurrentVersion.ThumbnailId, work.ThumbnailId);
        Assert.DoesNotContain(gallery.Works, item => item.WorkId == privateWork.Id);
    }

    [Fact]
    public async Task Recent_RespectsTheRequestedLimit()
    {
        var client = (await factory.MemberAsync()).Client(factory);
        for (var i = 0; i < 3; i++)
        {
            var work = await client.ShareWorkAsync();
            await client.PutAsync($"/works/{work.Id}/exhibited", null);
        }

        var gallery = await factory.CreateClient().GetFromJsonAsync<CommunityGalleryResponse>("/gallery/recent?limit=2");

        Assert.Equal(2, gallery!.Works.Count);
    }
}
