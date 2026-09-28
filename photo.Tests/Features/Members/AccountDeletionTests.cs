using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Auth;
using photo.Api.Features.Critique;
using photo.Api.Features.Groups;
using photo.Api.Features.MemberGallery;
using photo.Api.Features.Members;
using photo.Api.Features.Posts;
using photo.Api.Features.Works;
using photo.Domain.Features.Identity;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Members;

[Collection(PhotoApiCollection.Name)]
public class AccountDeletionTests(PhotoApiFactory factory)
{
    private sealed record Account(
        TestMember Member,
        HttpClient Client,
        GroupResponse Group,
        WorkResponse Work,
        WorkResponse Unposted,
        PostResponse Original,
        PostResponse FollowUp,
        PostResponse OthersPost,
        CritiqueResponse CritiqueGiven);

    /// <summary>
    /// A Paid Tier Member with a Work Posted twice (original and Follow-up), an unposted Exhibited Work in a Series,
    /// and a Critique and an Appreciation given on someone else's Post.
    /// </summary>
    private async Task<Account> AccountAsync()
    {
        var siteAdmin = (await factory.SiteAdminAsync()).Client(factory);
        var group = await siteAdmin.CreateGroupAsync();
        var member = await factory.MemberAsync();
        await siteAdmin.PutAsync($"/admin/members/{member.Id}/paid-tier", null);
        var client = member.Client(factory);
        await client.JoinAsync(group.Id);

        var work = await client.ShareWorkAsync("Low tide at Toorbul");
        var original = await PostAsync(client, group.Id, work.Id);
        work = await client.AddVersionAsync(work.Id, "Lifted the shadows");
        var followUp = await PostAsync(client, group.Id, work.Id);

        var unposted = await client.ShareWorkAsync();
        await client.PutAsync($"/works/{unposted.Id}/exhibited", null);
        var series = await (await client.PostAsJsonAsync("/members/me/series", new CreateSeriesRequest("Mine", null)))
            .Content.ReadFromJsonAsync<SeriesResponse>();
        await client.PutAsJsonAsync($"/series/{series!.Id}/works", new SeriesWorksRequest([unposted.Id]));

        var other = (await factory.MemberAsync()).Client(factory);
        await other.JoinAsync(group.Id);
        var othersPost = await PostAsync(other, group.Id, (await other.ShareWorkAsync()).Id);
        var critique = await (await client.CritiqueAsync(othersPost.Id, text: "Lovely light")).Content.ReadFromJsonAsync<CritiqueResponse>();
        await client.PostAsync($"/posts/{othersPost.Id}/appreciation", null);

        return new Account(member, client, group, work, unposted, original, followUp, othersPost, critique!);
    }

    private static async Task<PostResponse> PostAsync(HttpClient client, Guid groupId, Guid workId)
    {
        var response = await client.PostAsJsonAsync($"/groups/{groupId}/posts", new CreatePostRequest(workId, null, true, true));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<PostResponse>())!;
    }

    [Fact]
    public async Task Deletion_RemovesPersonalData_AndEverythingTheMemberOwns()
    {
        var a = await AccountAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await a.Client.DeleteAsync("/members/me")).StatusCode);

        await using var db = factory.CreateDbContext();
        var row = await db.Users.SingleAsync(u => u.Id == new MemberId(a.Member.Id));
        Assert.IsType<DeletedMember>(row);
        Assert.Equal(DeletedMember.ShownAs, row.DisplayName.Value);
        Assert.DoesNotContain(a.Member.Alias, row.Email);
        Assert.Null(row.EditingSoftwarePreference);
        Assert.False(await db.Works.AnyAsync(w => w.OwnerId == new MemberId(a.Member.Id)));
        Assert.False(await db.Series.AnyAsync(s => s.OwnerId == new MemberId(a.Member.Id)));
        Assert.False(await db.GroupMemberships.AnyAsync(m => m.MemberId == new MemberId(a.Member.Id)));

        var guest = factory.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/posts/{a.Original.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/posts/{a.FollowUp.Id}")).StatusCode);
        Assert.Contains(factory.Blobs.Deleted, b => b.Value == a.Unposted.CurrentVersion.MasterId);
    }

    [Fact]
    public async Task CritiquesAndAppreciationGiven_StayAnonymised()
    {
        var a = await AccountAsync();

        await a.Client.DeleteAsync("/members/me");

        var guest = factory.CreateClient();
        var critique = (await guest.GetFromJsonAsync<List<CritiqueResponse>>($"/posts/{a.OthersPost.Id}/critiques"))!.Single();
        Assert.Equal((a.CritiqueGiven.Id, DeletedMember.ShownAs, "Lovely light"), (critique.Id, critique.CriticAlias, critique.Text));
        Assert.Equal(1, (await guest.GetFromJsonAsync<PostResponse>($"/posts/{a.OthersPost.Id}"))!.AppreciationCount);
    }

    [Fact]
    public async Task TokensStopWorking_OnceTheAccountIsDeleted()
    {
        var a = await AccountAsync();

        await a.Client.DeleteAsync("/members/me");

        Assert.Equal(HttpStatusCode.Unauthorized, (await a.Client.GetAsync("/members/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await a.Client.GetAsync("/works/mine")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await a.Client.DeleteAsync("/members/me")).StatusCode);
    }

    [Fact]
    public async Task KeepingPosts_LeavesEachAnonymised_ShowingOnlyItsOwnVersion()
    {
        var a = await AccountAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await a.Client.DeleteAsync("/members/me?keepPosts=true")).StatusCode);

        var guest = factory.CreateClient();
        var original = await guest.GetFromJsonAsync<PostResponse>($"/posts/{a.Original.Id}");
        var followUp = await guest.GetFromJsonAsync<PostResponse>($"/posts/{a.FollowUp.Id}");
        Assert.Equal(DeletedMember.ShownAs, original!.MemberAlias);
        Assert.Equal(DeletedMember.ShownAs, followUp!.MemberAlias);
        Assert.NotEqual(original.WorkId, followUp.WorkId);
        Assert.Equal((1, (string?)null, (string?)null), (followUp.VersionNumber, followUp.VersionNote, followUp.ShootingContext));
        Assert.Single((await guest.GetFromJsonAsync<FollowUpThreadResponse>($"/posts/{a.FollowUp.Id}/follow-ups"))!.Posts);
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/images/{followUp.ThumbnailId}")).StatusCode);

        var gallery = await guest.GetFromJsonAsync<GalleryResponse>($"/members/{a.Member.Id}/gallery");
        Assert.Empty(gallery!.Works);
        await using var db = factory.CreateDbContext();
        Assert.False(await db.Series.AnyAsync(s => s.OwnerId == new MemberId(a.Member.Id)));
        Assert.Equal(2, await db.Works.CountAsync(w => w.OwnerId == new MemberId(a.Member.Id)));
    }

    [Fact]
    public async Task DeletedAlias_IsReserved()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/auth/register",
            new RegisterRequest($"x-{Guid.NewGuid():N}@example.com", "deleted member", "P@ssword1!"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task DataExport_IsGeneratedInTheBackground_AndDownloadsAsJson()
    {
        var a = await AccountAsync();

        var requested = await a.Client.PostAsync("/members/me/data-export", null);
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);

        DataExportResponse? status = null;
        for (var attempt = 0; attempt < 50 && status?.Status != "ready"; attempt++)
        {
            if (attempt > 0) await Task.Delay(200);
            status = await a.Client.GetFromJsonAsync<DataExportResponse>("/members/me/data-export");
        }
        Assert.Equal("ready", status!.Status);

        var download = await a.Client.GetAsync(status.DownloadUrl);
        Assert.Equal("application/json", download.Content.Headers.ContentType!.MediaType);
        Assert.Contains(".json", download.Content.Headers.ContentDisposition!.FileNameStar ?? download.Content.Headers.ContentDisposition.FileName);

        using var json = JsonDocument.Parse(await download.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.Equal(a.Member.Alias, root.GetProperty("profile").GetProperty("alias").GetString());
        Assert.Contains("@example.com", root.GetProperty("profile").GetProperty("email").GetString());
        Assert.Equal(2, root.GetProperty("works").GetArrayLength());
        Assert.Equal(2, root.GetProperty("posts").GetArrayLength());
        Assert.Equal(1, root.GetProperty("series").GetArrayLength());
        Assert.Equal("Lovely light", root.GetProperty("critiquesGiven")[0].GetProperty("text").GetString());
        Assert.Equal(1, root.GetProperty("appreciationsGiven").GetArrayLength());
        Assert.Equal(1, root.GetProperty("groupMemberships").GetArrayLength());
        foreach (var category in new[] { "eventRsvps", "shootInvitesHosted", "shootInviteAnswers", "reportsFiled", "groupAdminAppointments" })
            Assert.True(root.TryGetProperty(category, out _), $"missing {category}");
    }

    [Fact]
    public async Task DataExport_IsOnlyForTheSignedInMember()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().PostAsync("/members/me/data-export", null)).StatusCode);
        var member = (await factory.MemberAsync()).Client(factory);
        Assert.Equal(HttpStatusCode.NotFound, (await member.GetAsync("/members/me/data-export")).StatusCode);
    }
}
