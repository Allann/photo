using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.Groups;
using photo.Api.Features.Posts;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Groups;

[Collection(PhotoApiCollection.Name)]
public class GroupAdminTests(PhotoApiFactory factory)
{
    private async Task<HttpClient> SiteAdminAsync() => (await factory.SiteAdminAsync()).Client(factory);

    /// <summary>A Group with one Post in it, returning the Post's id.</summary>
    private async Task<(GroupResponse Group, Guid PostId)> GroupWithPostAsync()
    {
        var group = await (await SiteAdminAsync()).CreateGroupAsync();
        var author = (await factory.MemberAsync()).Client(factory);
        await author.JoinAsync(group.Id);
        var work = await author.ShareWorkAsync();
        var response = await author.PostAsJsonAsync($"/groups/{group.Id}/posts", new CreatePostRequest(work.Id, null, true, false));
        return (group, (await response.Content.ReadFromJsonAsync<PostResponse>())!.Id);
    }

    [Fact]
    public async Task AppointingFreeTierMember_IsRejected()
    {
        var siteAdmin = await SiteAdminAsync();
        var group = await siteAdmin.CreateGroupAsync();
        var member = await factory.MemberAsync();

        var response = await siteAdmin.PutAsync($"/admin/groups/{group.Id}/admins/{member.Id}", null);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task AppointedPaidMember_ModeratesTheirGroup()
    {
        var (group, postId) = await GroupWithPostAsync();
        var admin = (await factory.AppointedGroupAdminAsync(group.Id)).Client(factory);

        var response = await admin.DeleteAsync($"/admin/groups/{group.Id}/posts/{postId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task PowersEnd_TheMomentThePaidTierEnds()
    {
        var (group, postId) = await GroupWithPostAsync();
        var admin = await factory.AppointedGroupAdminAsync(group.Id);

        await (await SiteAdminAsync()).DeleteAsync($"/admin/members/{admin.Id}/paid-tier");

        var response = await admin.Client(factory).DeleteAsync($"/admin/groups/{group.Id}/posts/{postId}");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var groups = await (await SiteAdminAsync()).GetFromJsonAsync<List<AdminGroupResponse>>("/admin/groups?withoutGroupAdmin=true");
        Assert.Contains(groups!, g => g.Id == group.Id);
    }

    [Fact]
    public async Task Renewal_DoesNotRestoreTheRole_ButPromptsTheSiteAdminToReAppoint()
    {
        var (group, postId) = await GroupWithPostAsync();
        var admin = await factory.AppointedGroupAdminAsync(group.Id);
        var siteAdmin = await SiteAdminAsync();
        await siteAdmin.DeleteAsync($"/admin/members/{admin.Id}/paid-tier");

        var beforeRenewal = await siteAdmin.GetFromJsonAsync<List<GroupAdminRenewalResponse>>("/admin/group-admin-renewals");
        await siteAdmin.PutAsync($"/admin/members/{admin.Id}/paid-tier", null);

        Assert.DoesNotContain(beforeRenewal!, r => r.MemberId == admin.Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.Client(factory).DeleteAsync($"/admin/groups/{group.Id}/posts/{postId}")).StatusCode);
        var renewals = await siteAdmin.GetFromJsonAsync<List<GroupAdminRenewalResponse>>("/admin/group-admin-renewals");
        Assert.Contains(renewals!, r => r.MemberId == admin.Id && r.GroupId == group.Id && r.GroupName == group.Name);

        Assert.Equal(HttpStatusCode.NoContent, (await siteAdmin.PutAsync($"/admin/groups/{group.Id}/admins/{admin.Id}", null)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.Client(factory).DeleteAsync($"/admin/groups/{group.Id}/posts/{postId}")).StatusCode);
        var settled = await siteAdmin.GetFromJsonAsync<List<GroupAdminRenewalResponse>>("/admin/group-admin-renewals");
        Assert.DoesNotContain(settled!, r => r.MemberId == admin.Id);
    }

    [Fact]
    public async Task SiteAdminGroupList_FlagsGroupsWithoutAGroupAdmin()
    {
        var siteAdmin = await SiteAdminAsync();
        var moderated = await siteAdmin.CreateGroupAsync();
        var unmoderated = await siteAdmin.CreateGroupAsync();
        var admin = await factory.AppointedGroupAdminAsync(moderated.Id);

        var all = await siteAdmin.GetFromJsonAsync<List<AdminGroupResponse>>("/admin/groups");
        var flagged = await siteAdmin.GetFromJsonAsync<List<AdminGroupResponse>>("/admin/groups?withoutGroupAdmin=true");

        var listed = all!.Single(g => g.Id == moderated.Id);
        Assert.True(listed.HasGroupAdmin);
        Assert.Equal(admin.Id, listed.Admins.Single().MemberId);
        Assert.False(all!.Single(g => g.Id == unmoderated.Id).HasGroupAdmin);
        Assert.Contains(flagged!, g => g.Id == unmoderated.Id);
        Assert.DoesNotContain(flagged!, g => g.Id == moderated.Id);
    }

    [Fact]
    public async Task SiteAdmin_DismissesAGroupAdmin()
    {
        var (group, postId) = await GroupWithPostAsync();
        var admin = await factory.AppointedGroupAdminAsync(group.Id);

        var response = await (await SiteAdminAsync()).DeleteAsync($"/admin/groups/{group.Id}/admins/{admin.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.Client(factory).DeleteAsync($"/admin/groups/{group.Id}/posts/{postId}")).StatusCode);
    }

    [Fact]
    public async Task OnlyTheSiteAdmin_AppointsAndSeesTheGroupList()
    {
        var group = await (await SiteAdminAsync()).CreateGroupAsync();
        var groupAdmin = (await factory.AppointedGroupAdminAsync(group.Id)).Client(factory);
        var member = await factory.MemberAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await groupAdmin.PutAsync($"/admin/groups/{group.Id}/admins/{member.Id}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await groupAdmin.GetAsync("/admin/groups")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await groupAdmin.GetAsync("/admin/group-admin-renewals")).StatusCode);
    }
}
