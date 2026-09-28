using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.MemberGallery;
using photo.Api.Features.Works;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Works;

[Collection(PhotoApiCollection.Name)]
public class SeriesTests(PhotoApiFactory factory)
{
    private async Task<(TestMember Member, HttpClient Client)> PaidMemberAsync()
    {
        var admin = (await factory.SiteAdminAsync()).Client(factory);
        var member = await factory.MemberAsync();
        await admin.PutAsync($"/admin/members/{member.Id}/paid-tier", null);
        return (member, member.Client(factory));
    }

    private static async Task<WorkResponse> ExhibitedWorkAsync(HttpClient client)
    {
        var work = await client.ShareWorkAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsync($"/works/{work.Id}/exhibited", null)).StatusCode);
        return work;
    }

    private static async Task<SeriesResponse> CreateAsync(HttpClient client, string name = "Coastal birds", string? description = null)
    {
        var response = await client.PostAsJsonAsync("/members/me/series", new CreateSeriesRequest(name, description));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SeriesResponse>())!;
    }

    private static Task<HttpResponseMessage> SetWorksAsync(HttpClient client, Guid seriesId, params Guid[] workIds) =>
        client.PutAsJsonAsync($"/series/{seriesId}/works", new SeriesWorksRequest(workIds));

    [Fact]
    public async Task PaidMember_CreatesRenamesAndDescribesSeries()
    {
        var (_, client) = await PaidMemberAsync();
        var series = await CreateAsync(client, "Waders", "Low tide at Toorbul");

        var response = await client.PatchAsJsonAsync($"/series/{series.Id}", new UpdateSeriesRequest("Shorebirds", "Toorbul, winter"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var mine = (await client.GetFromJsonAsync<List<SeriesResponse>>("/members/me/series"))!;
        Assert.Equal(("Shorebirds", "Toorbul, winter"), (mine.Single().Name, mine.Single().Description));
    }

    [Fact]
    public async Task EmptyDescription_ClearsIt()
    {
        var (_, client) = await PaidMemberAsync();
        var series = await CreateAsync(client, "Waders", "Low tide");

        await client.PatchAsJsonAsync($"/series/{series.Id}", new UpdateSeriesRequest(null, ""));

        var mine = (await client.GetFromJsonAsync<List<SeriesResponse>>("/members/me/series"))!;
        Assert.Equal(("Waders", (string?)null), (mine.Single().Name, mine.Single().Description));
    }

    [Fact]
    public async Task Gallery_ShowsSeriesWithWorksInChosenOrder()
    {
        var (member, client) = await PaidMemberAsync();
        var a = await ExhibitedWorkAsync(client);
        var b = await ExhibitedWorkAsync(client);
        var c = await ExhibitedWorkAsync(client);
        var series = await CreateAsync(client);

        Assert.Equal(HttpStatusCode.OK, (await SetWorksAsync(client, series.Id, c.Id, a.Id, b.Id)).StatusCode);

        var gallery = await factory.CreateClient().GetFromJsonAsync<List<GallerySeriesResponse>>($"/members/{member.Id}/series");
        Assert.Equal([c.Id, a.Id, b.Id], gallery!.Single().Works.Select(w => w.WorkId));
    }

    [Fact]
    public async Task Series_AreReordered()
    {
        var (member, client) = await PaidMemberAsync();
        var first = await CreateAsync(client, "First");
        var second = await CreateAsync(client, "Second");

        var response = await client.PutAsJsonAsync("/members/me/series/order", new SeriesOrderRequest([second.Id, first.Id]));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var gallery = await factory.CreateClient().GetFromJsonAsync<List<GallerySeriesResponse>>($"/members/{member.Id}/series");
        Assert.Equal(["Second", "First"], gallery!.Select(s => s.Name));
    }

    [Fact]
    public async Task Reorder_MustListEverySeries()
    {
        var (_, client) = await PaidMemberAsync();
        var first = await CreateAsync(client, "First");
        await CreateAsync(client, "Second");

        var response = await client.PutAsJsonAsync("/members/me/series/order", new SeriesOrderRequest([first.Id]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AWork_CanBeInSeveralSeries()
    {
        var (_, client) = await PaidMemberAsync();
        var work = await ExhibitedWorkAsync(client);
        var one = await CreateAsync(client, "One");
        var two = await CreateAsync(client, "Two");

        await SetWorksAsync(client, one.Id, work.Id);
        await SetWorksAsync(client, two.Id, work.Id);

        var mine = await client.GetFromJsonAsync<List<SeriesResponse>>("/members/me/series");
        Assert.All(mine!, s => Assert.Equal([work.Id], s.WorkIds));
    }

    [Fact]
    public async Task OnlyExhibitedWorks_CanBeAdded()
    {
        var (_, client) = await PaidMemberAsync();
        var notExhibited = await client.ShareWorkAsync();
        var series = await CreateAsync(client);

        var response = await SetWorksAsync(client, series.Id, notExhibited.Id);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AnotherMembersWork_CannotBeAdded()
    {
        var (_, client) = await PaidMemberAsync();
        var (_, other) = await PaidMemberAsync();
        var theirs = await ExhibitedWorkAsync(other);
        var series = await CreateAsync(client);

        var response = await SetWorksAsync(client, series.Id, theirs.Id);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task RemovingWorkFromSeries_LeavesItExhibited()
    {
        var (_, client) = await PaidMemberAsync();
        var work = await ExhibitedWorkAsync(client);
        var series = await CreateAsync(client);
        await SetWorksAsync(client, series.Id, work.Id);

        await SetWorksAsync(client, series.Id);

        var reloaded = await client.GetFromJsonAsync<WorkResponse>($"/works/{work.Id}");
        Assert.True(reloaded!.Exhibited);
    }

    [Fact]
    public async Task Unexhibiting_RemovesWorkFromItsSeries_KeepingTheRestInOrder()
    {
        var (_, client) = await PaidMemberAsync();
        var a = await ExhibitedWorkAsync(client);
        var b = await ExhibitedWorkAsync(client);
        var c = await ExhibitedWorkAsync(client);
        var series = await CreateAsync(client);
        await SetWorksAsync(client, series.Id, a.Id, b.Id, c.Id);

        await client.DeleteAsync($"/works/{b.Id}/exhibited");

        var mine = await client.GetFromJsonAsync<List<SeriesResponse>>("/members/me/series");
        Assert.Equal([a.Id, c.Id], mine!.Single().WorkIds);
    }

    [Fact]
    public async Task DeletingSeries_KeepsWorksExhibited()
    {
        var (_, client) = await PaidMemberAsync();
        var work = await ExhibitedWorkAsync(client);
        var series = await CreateAsync(client);
        await SetWorksAsync(client, series.Id, work.Id);

        var response = await client.DeleteAsync($"/series/{series.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<List<SeriesResponse>>("/members/me/series"))!);
        Assert.True((await client.GetFromJsonAsync<WorkResponse>($"/works/{work.Id}"))!.Exhibited);
    }

    [Fact]
    public async Task FreeTierMember_CannotCreateSeries()
    {
        var client = (await factory.MemberAsync()).Client(factory);

        var response = await client.PostAsJsonAsync("/members/me/series", new CreateSeriesRequest("Mine", null));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task LapsedMember_CannotChangeSeries_ButCanDeleteThem()
    {
        var admin = (await factory.SiteAdminAsync()).Client(factory);
        var (member, client) = await PaidMemberAsync();
        var work = await ExhibitedWorkAsync(client);
        var series = await CreateAsync(client);
        await admin.DeleteAsync($"/admin/members/{member.Id}/paid-tier");

        Assert.Equal(HttpStatusCode.Forbidden, (await SetWorksAsync(client, series.Id, work.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync($"/series/{series.Id}", new UpdateSeriesRequest("x", null))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/series/{series.Id}")).StatusCode);
    }

    [Fact]
    public async Task OtherMember_CannotChangeOrDeleteSeries()
    {
        var (_, client) = await PaidMemberAsync();
        var (_, other) = await PaidMemberAsync();
        var series = await CreateAsync(client);

        Assert.Equal(HttpStatusCode.Forbidden, (await other.PatchAsJsonAsync($"/series/{series.Id}", new UpdateSeriesRequest("x", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync($"/series/{series.Id}")).StatusCode);
    }

    [Fact]
    public async Task InvalidName_Returns400()
    {
        var (_, client) = await PaidMemberAsync();

        var response = await client.PostAsJsonAsync("/members/me/series", new CreateSeriesRequest("   ", null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
