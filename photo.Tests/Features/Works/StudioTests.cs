using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.Works;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Works;

[Collection(PhotoApiCollection.Name)]
public class StudioTests(PhotoApiFactory factory)
{
    [Fact]
    public async Task Studio_ListsAllOfTheMembersWorks_AndNoOneElses()
    {
        var member = await factory.MemberAsync();
        var other = await factory.MemberAsync();
        var client = member.Client(factory);
        var first = await client.ShareWorkAsync();
        var second = await client.ShareWorkAsync();
        await other.Client(factory).ShareWorkAsync();

        var works = await client.GetFromJsonAsync<List<WorkResponse>>("/works/mine");

        Assert.Equal([second.Id, first.Id], works!.Select(w => w.Id));
    }

    [Fact]
    public async Task Studio_Guest_Returns401()
    {
        var response = await factory.CreateClient().GetAsync("/works/mine");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task StudioWork_OtherMember_Returns403()
    {
        var owner = await factory.MemberAsync();
        var other = await factory.MemberAsync();
        var work = await owner.Client(factory).ShareWorkAsync();

        var response = await other.Client(factory).GetAsync($"/works/{work.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task StudioWork_Guest_Returns401()
    {
        var owner = await factory.MemberAsync();
        var work = await owner.Client(factory).ShareWorkAsync();

        var response = await factory.CreateClient().GetAsync($"/works/{work.Id}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Image_Owner_CanFetchMaster()
    {
        var owner = await factory.MemberAsync();
        var client = owner.Client(factory);
        var work = await client.ShareWorkAsync();

        var response = await client.GetAsync($"/images/{work.CurrentVersion.MasterId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/jpeg", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Image_Guest_CannotFetchUnsharedWork()
    {
        var owner = await factory.MemberAsync();
        var work = await owner.Client(factory).ShareWorkAsync();
        var guest = factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/images/{work.CurrentVersion.ThumbnailId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/images/{work.CurrentVersion.MasterId}")).StatusCode);
    }
}
