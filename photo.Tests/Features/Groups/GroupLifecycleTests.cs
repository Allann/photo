using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.Groups;
using photo.Api.Features.Posts;
using photo.Domain.Features.Groups;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Groups;

[Collection(PhotoApiCollection.Name)]
public class GroupLifecycleTests(PhotoApiFactory factory)
{
    private static readonly DateOnly Day0 = new(2030, 1, 1);

    private async Task<HttpClient> SiteAdminAsync() => (await factory.SiteAdminAsync()).Client(factory);

    private async Task<GroupResponse> GroupAsync(int threshold)
    {
        var siteAdmin = await SiteAdminAsync();
        var node = await siteAdmin.CreateNodeAsync();
        var response = await siteAdmin.PostAsJsonAsync("/admin/groups",
            new CreateGroupRequest($"Group {Guid.NewGuid():N}"[..20], [node.Id], threshold));
        return (await response.Content.ReadFromJsonAsync<GroupResponse>())!;
    }

    private async Task<string> CheckAsync(Guid groupId, DateOnly today)
    {
        await using var db = factory.CreateDbContext();
        var group = await GroupLifecycle.CheckGroupAsync(db, new GroupId(groupId), today, CancellationToken.None);
        return group switch { ArchivedGroup => "Archived", DormantGroup => "Dormant", _ => "Active" };
    }

    private async Task<AdminGroupResponse> AdminViewAsync(Guid groupId) =>
        (await (await SiteAdminAsync()).GetFromJsonAsync<List<AdminGroupResponse>>("/admin/groups"))!.Single(g => g.Id == groupId);

    private async Task<GroupResponse> DormantGroupAsync(int threshold = 1)
    {
        var group = await GroupAsync(threshold);
        await CheckAsync(group.Id, Day0);
        Assert.Equal("Dormant", await CheckAsync(group.Id, Day0.AddDays(90)));
        return group;
    }

    [Fact]
    public async Task BelowThresholdFor90Days_BecomesDormant()
    {
        var group = await GroupAsync(threshold: 15);

        Assert.Equal("Active", await CheckAsync(group.Id, Day0));
        Assert.Equal(Day0, (await AdminViewAsync(group.Id)).BelowThresholdSince);
        Assert.Equal("Active", await CheckAsync(group.Id, Day0.AddDays(89)));
        Assert.Equal("Dormant", await CheckAsync(group.Id, Day0.AddDays(90)));

        var view = await AdminViewAsync(group.Id);
        Assert.Equal(("Dormant", Day0.AddDays(90)), (view.Status, view.DormantSince));
        var publicView = await factory.CreateClient().GetFromJsonAsync<GroupResponse>($"/groups/{group.Id}");
        Assert.Equal("Dormant", publicView!.Status);
    }

    [Fact]
    public async Task RisingBackToThreshold_ResetsTheTimer()
    {
        var group = await GroupAsync(threshold: 1);
        var member = (await factory.MemberAsync()).Client(factory);
        await CheckAsync(group.Id, Day0);

        await member.JoinAsync(group.Id);
        await CheckAsync(group.Id, Day0.AddDays(50));
        Assert.Null((await AdminViewAsync(group.Id)).BelowThresholdSince);

        await member.DeleteAsync($"/groups/{group.Id}/memberships/me");
        await CheckAsync(group.Id, Day0.AddDays(60));

        Assert.Equal("Active", await CheckAsync(group.Id, Day0.AddDays(149)));
        Assert.Equal("Dormant", await CheckAsync(group.Id, Day0.AddDays(150)));
    }

    [Fact]
    public async Task DormantGroup_ReactivatesWhenMembershipRecovers()
    {
        var group = await DormantGroupAsync(threshold: 1);
        await (await factory.MemberAsync()).Client(factory).JoinAsync(group.Id);

        Assert.Equal("Active", await CheckAsync(group.Id, Day0.AddDays(91)));
        Assert.Null((await AdminViewAsync(group.Id)).DormantSince);
    }

    [Fact]
    public async Task DormantGroup_ReactivatesWhenAGroupAdminIsAppointed()
    {
        var group = await DormantGroupAsync();

        await factory.AppointedGroupAdminAsync(group.Id);

        Assert.Equal("Active", (await AdminViewAsync(group.Id)).Status);
    }

    [Fact]
    public async Task SiteAdmin_ArchivesADormantGroup_WhoseContentStaysReadable()
    {
        var group = await GroupAsync(threshold: 5);
        var author = (await factory.MemberAsync()).Client(factory);
        await author.JoinAsync(group.Id);
        var work = await author.ShareWorkAsync();
        var posted = await author.PostAsJsonAsync($"/groups/{group.Id}/posts", new CreatePostRequest(work.Id, null, true, false));
        var post = (await posted.Content.ReadFromJsonAsync<PostResponse>())!;
        await CheckAsync(group.Id, Day0);
        await CheckAsync(group.Id, Day0.AddDays(90));

        var response = await (await SiteAdminAsync()).PostAsync($"/admin/groups/{group.Id}/archive", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("Archived", (await AdminViewAsync(group.Id)).Status);
        var guest = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/posts/{post.Id}")).StatusCode);
        Assert.Contains((await guest.GetFromJsonAsync<List<PostResponse>>($"/groups/{group.Id}/posts"))!, p => p.Id == post.Id);

        var join = await (await factory.MemberAsync()).Client(factory).PostAsync($"/groups/{group.Id}/memberships", null);
        var newPost = await author.PostAsJsonAsync($"/groups/{group.Id}/posts",
            new CreatePostRequest((await author.ShareWorkAsync()).Id, null, true, false));
        Assert.Equal(HttpStatusCode.Conflict, join.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, newPost.StatusCode);
    }

    [Fact]
    public async Task SiteAdmin_RenamesActiveAndDormantGroups_ButNotArchivedOnes()
    {
        var siteAdmin = await SiteAdminAsync();
        var active = await GroupAsync(threshold: 1);
        var dormant = await DormantGroupAsync();

        var renamedActive = await siteAdmin.PatchAsJsonAsync($"/admin/groups/{active.Id}", new RenameGroupRequest("Harbour Lights"));
        var renamedDormant = await siteAdmin.PatchAsJsonAsync($"/admin/groups/{dormant.Id}", new RenameGroupRequest("Quiet Coast"));

        Assert.Equal(HttpStatusCode.OK, renamedActive.StatusCode);
        Assert.Equal("Harbour Lights", (await renamedActive.Content.ReadFromJsonAsync<GroupResponse>())!.Name);
        Assert.Equal("Quiet Coast", (await AdminViewAsync(dormant.Id)).Name);
        Assert.Equal("Dormant", (await AdminViewAsync(dormant.Id)).Status);

        await siteAdmin.PostAsync($"/admin/groups/{dormant.Id}/archive", null);
        var archived = await siteAdmin.PatchAsJsonAsync($"/admin/groups/{dormant.Id}", new RenameGroupRequest("Too Late"));
        var archivedLink = await siteAdmin.PostAsJsonAsync($"/admin/groups/{dormant.Id}/taxonomy",
            new LinkTaxonomyNodeRequest((await siteAdmin.CreateNodeAsync()).Id));
        Assert.Equal(HttpStatusCode.Conflict, archived.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, archivedLink.StatusCode);
        Assert.Equal("Quiet Coast", (await AdminViewAsync(dormant.Id)).Name);
    }

    [Fact]
    public async Task OnlyDormantGroups_CanBeArchived()
    {
        var active = await GroupAsync(threshold: 1);
        var siteAdmin = await SiteAdminAsync();

        Assert.Equal(HttpStatusCode.Conflict, (await siteAdmin.PostAsync($"/admin/groups/{active.Id}/archive", null)).StatusCode);

        var dormant = await DormantGroupAsync();
        await siteAdmin.PostAsync($"/admin/groups/{dormant.Id}/archive", null);
        Assert.Equal(HttpStatusCode.Conflict, (await siteAdmin.PostAsync($"/admin/groups/{dormant.Id}/archive", null)).StatusCode);
        Assert.Equal("Archived", await CheckAsync(dormant.Id, Day0.AddDays(500)));
    }

    [Fact]
    public async Task OnlyTheSiteAdmin_Archives()
    {
        var group = await DormantGroupAsync();
        var member = (await factory.MemberAsync()).Client(factory);

        Assert.Equal(HttpStatusCode.Forbidden, (await member.PostAsync($"/admin/groups/{group.Id}/archive", null)).StatusCode);
    }

    [Fact]
    public async Task AdminGroupList_ShowsEveryLifecycleStatus()
    {
        var active = await GroupAsync(threshold: 1);
        var dormant = await DormantGroupAsync();
        var archived = await DormantGroupAsync();
        await (await SiteAdminAsync()).PostAsync($"/admin/groups/{archived.Id}/archive", null);

        var groups = await (await SiteAdminAsync()).GetFromJsonAsync<List<AdminGroupResponse>>("/admin/groups");

        Assert.Equal("Active", groups!.Single(g => g.Id == active.Id).Status);
        Assert.Equal("Dormant", groups.Single(g => g.Id == dormant.Id).Status);
        Assert.Equal("Archived", groups.Single(g => g.Id == archived.Id).Status);
    }
}
