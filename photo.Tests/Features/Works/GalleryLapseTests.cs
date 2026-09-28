using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using photo.Api.Features.MemberGallery;
using photo.Api.Features.Posts;
using photo.Api.Features.Works;
using photo.Domain.Features.Shared;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Works;

[Collection(PhotoApiCollection.Name)]
public class GalleryLapseTests(PhotoApiFactory factory)
{
    private sealed record Gallery(TestMember Member, HttpClient Client, List<WorkResponse> Works, SeriesResponse Series);

    /// <summary>A Paid Tier Member with 12 Exhibited Works (in that gallery order) and one Series holding the last two.</summary>
    private async Task<Gallery> PaidGalleryAsync()
    {
        var admin = (await factory.SiteAdminAsync()).Client(factory);
        var member = await factory.MemberAsync();
        await admin.PutAsync($"/admin/members/{member.Id}/paid-tier", null);
        var client = member.Client(factory);

        var works = new List<WorkResponse>();
        for (var i = 0; i < 12; i++)
        {
            var work = await client.ShareWorkAsync($"Work {i + 1}");
            Assert.Equal(HttpStatusCode.OK, (await client.PutAsync($"/works/{work.Id}/exhibited", null)).StatusCode);
            works.Add(work);
        }

        var created = await client.PostAsJsonAsync("/members/me/series", new CreateSeriesRequest("Late light", null));
        var series = (await created.Content.ReadFromJsonAsync<SeriesResponse>())!;
        await client.PutAsJsonAsync($"/series/{series.Id}/works", new SeriesWorksRequest([works[10].Id, works[11].Id]));
        return new Gallery(member, client, works, series);
    }

    private async Task LapseAsync(Gallery g, int daysAgo = 0)
    {
        var admin = (await factory.SiteAdminAsync()).Client(factory);
        await admin.DeleteAsync($"/admin/members/{g.Member.Id}/paid-tier");
        if (daysAgo == 0) return;

        await using var db = factory.CreateDbContext();
        var endedAt = DateTime.UtcNow.AddDays(-daysAgo);
        await db.Database.ExecuteSqlAsync($"UPDATE app_user SET paid_tier_ended_at = {endedAt} WHERE id = {g.Member.Id}");
    }

    private async Task ApplyDueLapsesAsync()
    {
        await using var db = factory.CreateDbContext();
        await GalleryLapse.ApplyDueAsync(db, new UtcTimestamp(DateTime.UtcNow), CancellationToken.None);
    }

    private async Task<List<Guid>> ExhibitedAsync(Gallery g) =>
        (await factory.CreateClient().GetFromJsonAsync<GalleryResponse>($"/members/{g.Member.Id}/gallery?pageSize=100"))!
            .Works.Select(w => w.WorkId).ToList();

    private async Task<List<GallerySeriesResponse>> GallerySeriesAsync(Gallery g) =>
        (await factory.CreateClient().GetFromJsonAsync<List<GallerySeriesResponse>>($"/members/{g.Member.Id}/series"))!;

    private static async Task<LapseStatusResponse> StatusAsync(Gallery g) =>
        (await g.Client.GetFromJsonAsync<LapseStatusResponse>("/members/me/gallery/lapse"))!;

    [Fact]
    public async Task DuringGrace_GalleryAndSeriesAreUnchanged_AndTheMemberIsPrompted()
    {
        var g = await PaidGalleryAsync();
        await LapseAsync(g, daysAgo: 29);

        await ApplyDueLapsesAsync();

        Assert.Equal(12, (await ExhibitedAsync(g)).Count);
        Assert.Single(await GallerySeriesAsync(g));
        var status = await StatusAsync(g);
        Assert.Equal("grace", status.State);
        Assert.NotNull(status.GraceEndsAt);
        Assert.Equal(10, status.KeepLimit);
    }

    [Fact]
    public async Task AfterGrace_TheFirstTenInGalleryOrderStay_ByDefault_AndSeriesAreHidden()
    {
        var g = await PaidGalleryAsync();
        await LapseAsync(g, daysAgo: 31);

        await ApplyDueLapsesAsync();

        Assert.Equal(g.Works.Take(10).Select(w => w.Id), await ExhibitedAsync(g));
        Assert.Empty(await GallerySeriesAsync(g));
        var status = await StatusAsync(g);
        Assert.Equal(("lapsed", 2, false), (status.State, status.SuspendedWorkCount, status.CanRestore));
    }

    [Fact]
    public async Task AfterGrace_TheChosenTenStay()
    {
        var g = await PaidGalleryAsync();
        await LapseAsync(g);
        var chosen = g.Works.Skip(2).Select(w => w.Id).ToList();
        Assert.Equal(HttpStatusCode.NoContent, (await g.Client.PutAsJsonAsync("/members/me/gallery/keep", new KeepAfterLapseRequest(chosen))).StatusCode);
        Assert.Equal(chosen.Order(), (await StatusAsync(g)).KeptWorkIds.Order());

        await LapseAsync(g, daysAgo: 31);
        await ApplyDueLapsesAsync();

        Assert.Equal(chosen, await ExhibitedAsync(g));
    }

    [Fact]
    public async Task AfterGrace_AShortPick_IsToppedUpFromGalleryOrder()
    {
        var g = await PaidGalleryAsync();
        await LapseAsync(g);
        await g.Client.PutAsJsonAsync("/members/me/gallery/keep", new KeepAfterLapseRequest([g.Works[11].Id]));
        await LapseAsync(g, daysAgo: 31);

        await ApplyDueLapsesAsync();

        var exhibited = await ExhibitedAsync(g);
        Assert.Equal(10, exhibited.Count);
        Assert.Contains(g.Works[11].Id, exhibited);
        Assert.Equal(g.Works.Take(9).Select(w => w.Id), exhibited.Where(id => id != g.Works[11].Id));
    }

    [Fact]
    public async Task Lapse_DeletesNothing()
    {
        var g = await PaidGalleryAsync();
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        await g.Client.JoinAsync(group.Id);
        var posted = await g.Client.PostAsJsonAsync($"/groups/{group.Id}/posts", new CreatePostRequest(g.Works[11].Id, null, true, true));
        var post = (await posted.Content.ReadFromJsonAsync<PostResponse>())!;
        await (await factory.MemberAsync()).Client(factory).CritiqueAsync(post.Id);
        await LapseAsync(g, daysAgo: 31);

        await ApplyDueLapsesAsync();

        Assert.Equal(12, (await g.Client.GetFromJsonAsync<List<WorkResponse>>("/works/mine"))!.Count);
        Assert.Single((await g.Client.GetFromJsonAsync<List<SeriesResponse>>("/members/me/series"))!);
        var reloaded = await g.Client.GetFromJsonAsync<PostResponse>($"/posts/{post.Id}");
        Assert.Equal(1, reloaded!.CritiqueCount);
    }

    [Fact]
    public async Task Renewing_BringsSeriesBack_AndRestoreReExhibitsTheLapsedWorks()
    {
        var g = await PaidGalleryAsync();
        await LapseAsync(g, daysAgo: 31);
        await ApplyDueLapsesAsync();
        var admin = (await factory.SiteAdminAsync()).Client(factory);

        await admin.PutAsync($"/admin/members/{g.Member.Id}/paid-tier", null);

        var series = await GallerySeriesAsync(g);
        Assert.Empty(series.Single().Works);
        Assert.True((await StatusAsync(g)).CanRestore);

        var restore = await g.Client.PostAsync("/members/me/gallery/restore", null);

        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        Assert.Equal(g.Works.Select(w => w.Id), await ExhibitedAsync(g));
        Assert.Equal([g.Works[10].Id, g.Works[11].Id], (await GallerySeriesAsync(g)).Single().Works.Select(w => w.WorkId));
        Assert.Equal(0, (await StatusAsync(g)).SuspendedWorkCount);
    }

    [Fact]
    public async Task ApplyingTwice_ChangesNothingMore()
    {
        var g = await PaidGalleryAsync();
        await LapseAsync(g, daysAgo: 31);

        await ApplyDueLapsesAsync();
        await ApplyDueLapsesAsync();

        Assert.Equal(10, (await ExhibitedAsync(g)).Count);
        Assert.Equal(2, (await StatusAsync(g)).SuspendedWorkCount);
    }

    [Fact]
    public async Task Keep_IsOnlyForTheGracePeriod_AndAtMostTen()
    {
        var g = await PaidGalleryAsync();
        var paidAttempt = await g.Client.PutAsJsonAsync("/members/me/gallery/keep", new KeepAfterLapseRequest([g.Works[0].Id]));
        await LapseAsync(g);
        var tooMany = await g.Client.PutAsJsonAsync("/members/me/gallery/keep", new KeepAfterLapseRequest(g.Works.Select(w => w.Id).ToList()));

        Assert.Equal(HttpStatusCode.Conflict, paidAttempt.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
    }

    [Fact]
    public async Task Restore_RequiresThePaidTier()
    {
        var g = await PaidGalleryAsync();
        await LapseAsync(g, daysAgo: 31);
        await ApplyDueLapsesAsync();

        var response = await g.Client.PostAsync("/members/me/gallery/restore", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
