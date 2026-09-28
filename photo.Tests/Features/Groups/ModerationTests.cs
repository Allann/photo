using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.Critique;
using photo.Api.Features.Groups;
using photo.Api.Features.Posts;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Groups;

[Collection(PhotoApiCollection.Name)]
public class ModerationTests(PhotoApiFactory factory)
{
    private sealed record Setup(GroupResponse Group, TestMember Author, HttpClient AuthorClient, HttpClient Admin, PostResponse Post);

    private async Task<Setup> GroupWithPostAndAdminAsync(bool critiqueRequested = false)
    {
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        var author = await factory.MemberAsync();
        var authorClient = author.Client(factory);
        await authorClient.JoinAsync(group.Id);
        var post = await PostAsync(authorClient, group.Id, critiqueRequested);
        var admin = (await factory.AppointedGroupAdminAsync(group.Id)).Client(factory);
        return new Setup(group, author, authorClient, admin, post);
    }

    private static async Task<PostResponse> PostAsync(HttpClient client, Guid groupId, bool critiqueRequested = false)
    {
        var work = await client.ShareWorkAsync();
        var response = await client.PostAsJsonAsync($"/groups/{groupId}/posts", new CreatePostRequest(work.Id, null, true, critiqueRequested));
        return (await response.Content.ReadFromJsonAsync<PostResponse>())!;
    }

    private async Task<HttpClient> AdminOfAnotherGroupAsync(Guid alsoJoin)
    {
        var other = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        var admin = (await factory.AppointedGroupAdminAsync(other.Id)).Client(factory);
        await admin.JoinAsync(alsoJoin);
        return admin;
    }

    private static Task<HttpResponseMessage> ReportAsync(HttpClient client, string path, string reason = "Not appropriate here") =>
        client.PostAsJsonAsync(path, new ReportRequest(reason));

    [Fact]
    public async Task GroupAdmin_PinsAPost_ToTheTopOfTheGroup_AndUnpinsIt()
    {
        var s = await GroupWithPostAndAdminAsync();
        var newer = await PostAsync(s.AuthorClient, s.Group.Id);

        Assert.Equal(HttpStatusCode.NoContent, (await s.Admin.PostAsync($"/groups/{s.Group.Id}/posts/{s.Post.Id}/pin", null)).StatusCode);

        var pinned = await factory.CreateClient().GetFromJsonAsync<List<PostResponse>>($"/groups/{s.Group.Id}/posts");
        Assert.Equal([s.Post.Id, newer.Id], pinned!.Select(p => p.Id));
        Assert.True(pinned[0].Pinned);

        Assert.Equal(HttpStatusCode.NoContent, (await s.Admin.DeleteAsync($"/groups/{s.Group.Id}/posts/{s.Post.Id}/pin")).StatusCode);
        var unpinned = await factory.CreateClient().GetFromJsonAsync<List<PostResponse>>($"/groups/{s.Group.Id}/posts");
        Assert.Equal([newer.Id, s.Post.Id], unpinned!.Select(p => p.Id));
    }

    [Fact]
    public async Task OnlyThisGroupsAdmin_CanPin()
    {
        var s = await GroupWithPostAndAdminAsync();
        var otherAdmin = await AdminOfAnotherGroupAsync(s.Group.Id);

        Assert.Equal(HttpStatusCode.Forbidden, (await otherAdmin.PostAsync($"/groups/{s.Group.Id}/posts/{s.Post.Id}/pin", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.AuthorClient.PostAsync($"/groups/{s.Group.Id}/posts/{s.Post.Id}/pin", null)).StatusCode);
    }

    [Fact]
    public async Task GroupAdmin_RemovesAMember_FromTheirGroupOnly()
    {
        var s = await GroupWithPostAndAdminAsync();
        var otherAdmin = await AdminOfAnotherGroupAsync(s.Group.Id);

        Assert.Equal(HttpStatusCode.Forbidden, (await otherAdmin.DeleteAsync($"/groups/{s.Group.Id}/members/{s.Author.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Admin.DeleteAsync($"/groups/{s.Group.Id}/members/{s.Author.Id}")).StatusCode);

        var view = await s.AuthorClient.GetFromJsonAsync<GroupResponse>($"/groups/{s.Group.Id}");
        Assert.False(view!.IsMember);
    }

    [Fact]
    public async Task SingleGroupView_SaysWhetherTheCallerCanModerate()
    {
        var s = await GroupWithPostAndAdminAsync();

        Assert.True((await s.Admin.GetFromJsonAsync<GroupResponse>($"/groups/{s.Group.Id}"))!.CanModerate);
        Assert.False((await s.AuthorClient.GetFromJsonAsync<GroupResponse>($"/groups/{s.Group.Id}"))!.CanModerate);
    }

    [Fact]
    public async Task AnyMember_ReportsAPost_Once()
    {
        var s = await GroupWithPostAndAdminAsync();
        var member = (await factory.MemberAsync()).Client(factory);

        var first = await ReportAsync(member, $"/posts/{s.Post.Id}/reports");
        var again = await ReportAsync(member, $"/posts/{s.Post.Id}/reports");
        var blank = await ReportAsync((await factory.MemberAsync()).Client(factory), $"/posts/{s.Post.Id}/reports", "  ");
        var guest = await ReportAsync(factory.CreateClient(), $"/posts/{s.Post.Id}/reports");

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, guest.StatusCode);
    }

    [Fact]
    public async Task AnyMember_ReportsACritique()
    {
        var s = await GroupWithPostAndAdminAsync(critiqueRequested: true);
        var critic = (await factory.MemberAsync()).Client(factory);
        var critique = await (await critic.CritiqueAsync(s.Post.Id)).Content.ReadFromJsonAsync<CritiqueResponse>();

        var response = await ReportAsync(s.AuthorClient, $"/critiques/{critique!.Id}/reports", "Personal attack");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var report = await response.Content.ReadFromJsonAsync<ReportResponse>();
        Assert.Equal(("critique", critique.Id, s.Post.Id), (report!.Target, report.CritiqueId!.Value, report.PostId));
    }

    [Fact]
    public async Task GroupAdmin_SeesTheirGroupsReports_SiteAdminSeesEveryGroups()
    {
        var s = await GroupWithPostAndAdminAsync();
        var t = await GroupWithPostAndAdminAsync();
        var member = (await factory.MemberAsync()).Client(factory);
        var inS = await (await ReportAsync(member, $"/posts/{s.Post.Id}/reports")).Content.ReadFromJsonAsync<ReportResponse>();
        var inT = await (await ReportAsync(member, $"/posts/{t.Post.Id}/reports")).Content.ReadFromJsonAsync<ReportResponse>();

        var forS = await s.Admin.GetFromJsonAsync<List<ReportResponse>>($"/admin/groups/{s.Group.Id}/reports");
        var all = await (await factory.SiteAdminAsync()).Client(factory).GetFromJsonAsync<List<ReportResponse>>("/admin/reports");

        Assert.Equal([inS!.Id], forS!.Select(r => r.Id));
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Admin.GetAsync($"/admin/groups/{t.Group.Id}/reports")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Admin.GetAsync("/admin/reports")).StatusCode);
        Assert.Contains(all!, r => r.Id == inS.Id);
        Assert.Contains(all!, r => r.Id == inT!.Id);
    }

    [Fact]
    public async Task Reports_AreResolvedByTheirGroupsAdmin_OrTheSiteAdmin_OnlyOnce()
    {
        var s = await GroupWithPostAndAdminAsync();
        var t = await GroupWithPostAndAdminAsync();
        var member = (await factory.MemberAsync()).Client(factory);
        var inS = (await (await ReportAsync(member, $"/posts/{s.Post.Id}/reports")).Content.ReadFromJsonAsync<ReportResponse>())!;
        var inT = (await (await ReportAsync(member, $"/posts/{t.Post.Id}/reports")).Content.ReadFromJsonAsync<ReportResponse>())!;
        var siteAdmin = (await factory.SiteAdminAsync()).Client(factory);

        Assert.Equal(HttpStatusCode.Forbidden, (await s.Admin.PostAsJsonAsync($"/admin/reports/{inT.Id}/resolve", new ResolveReportRequest(null))).StatusCode);
        var resolved = await s.Admin.PostAsJsonAsync($"/admin/reports/{inS.Id}/resolve", new ResolveReportRequest("Spoke to the author"));
        var again = await s.Admin.PostAsJsonAsync($"/admin/reports/{inS.Id}/resolve", new ResolveReportRequest(null));
        var bySiteAdmin = await siteAdmin.PostAsJsonAsync($"/admin/reports/{inT.Id}/resolve", new ResolveReportRequest(null));

        Assert.Equal(HttpStatusCode.OK, resolved.StatusCode);
        Assert.Equal("Spoke to the author", (await resolved.Content.ReadFromJsonAsync<ReportResponse>())!.ResolutionNote);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(HttpStatusCode.OK, bySiteAdmin.StatusCode);
        Assert.Empty((await s.Admin.GetFromJsonAsync<List<ReportResponse>>($"/admin/groups/{s.Group.Id}/reports"))!);
        var history = await s.Admin.GetFromJsonAsync<List<ReportResponse>>($"/admin/groups/{s.Group.Id}/reports?includeResolved=true");
        Assert.False(history!.Single().Open);
    }

    [Fact]
    public async Task RemovingAReportedPost_SettlesItsReports()
    {
        var s = await GroupWithPostAndAdminAsync();
        await ReportAsync((await factory.MemberAsync()).Client(factory), $"/posts/{s.Post.Id}/reports");

        await s.Admin.DeleteAsync($"/admin/groups/{s.Group.Id}/posts/{s.Post.Id}");

        Assert.Empty((await s.Admin.GetFromJsonAsync<List<ReportResponse>>($"/admin/groups/{s.Group.Id}/reports?includeResolved=true"))!);
    }
}
