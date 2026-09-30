using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.Groups;
using Microsoft.EntityFrameworkCore;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Groups;

[Collection(PhotoApiCollection.Name)]
public class GroupEndpointTests(PhotoApiFactory factory)
{
    [Fact]
    public async Task SiteAdmin_CreatesGroupLinkedToTaxonomyNodes()
    {
        var admin = (await factory.SiteAdminAsync()).Client(factory);
        var geo = await admin.CreateNodeAsync();
        var subject = await admin.CreateNodeAsync();

        var response = await admin.PostAsJsonAsync("/admin/groups",
            new CreateGroupRequest("Ipswich Bird Photographers", [geo.Id, subject.Id], null));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var group = (await response.Content.ReadFromJsonAsync<GroupResponse>())!;
        Assert.Equal("Active", group.Status);
        Assert.Equal(0, group.MemberCount);
        Assert.Equivalent(new[] { geo.Id, subject.Id }, group.TaxonomyNodeIds);
    }

    [Fact]
    public async Task Member_CannotCreateGroup()
    {
        var member = (await factory.MemberAsync()).Client(factory);

        var response = await member.PostAsJsonAsync("/admin/groups", new CreateGroupRequest("Nope", [Guid.NewGuid()], null));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CreateGroup_UnknownNode_Returns400()
    {
        var admin = (await factory.SiteAdminAsync()).Client(factory);

        var response = await admin.PostAsJsonAsync("/admin/groups", new CreateGroupRequest("Ghost", [Guid.NewGuid()], null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PaidTierMember_StartsAGroup_JoiningItAsGroupAdmin()
    {
        var siteAdmin = (await factory.SiteAdminAsync()).Client(factory);
        var node = await siteAdmin.CreateNodeAsync();
        var founder = await factory.MemberAsync();
        await siteAdmin.PutAsync($"/admin/members/{founder.Id}/paid-tier", null);
        var client = founder.Client(factory);

        var response = await client.PostAsJsonAsync("/groups", new StartGroupRequest("Dawn Patrol", [node.Id]));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var group = (await response.Content.ReadFromJsonAsync<GroupResponse>())!;
        Assert.Equal(("Dawn Patrol", "Active", 1, true), (group.Name, group.Status, group.MemberCount, group.IsMember));
        Assert.True((await client.GetFromJsonAsync<GroupResponse>($"/groups/{group.Id}"))!.CanModerate);
        var admin = (await siteAdmin.GetFromJsonAsync<List<AdminGroupResponse>>("/admin/groups"))!.Single(g => g.Id == group.Id);
        Assert.Equal(founder.Id, Assert.Single(admin.Admins).MemberId);
        Assert.Equal(15, admin.MemberThreshold);
        Assert.Contains((await client.GetFromJsonAsync<List<GroupResponse>>($"/groups?taxonomyNodeId={node.Id}"))!, g => g.Id == group.Id);
    }

    [Fact]
    public async Task FreeTierMember_CannotStartAGroup()
    {
        var node = await (await factory.SiteAdminAsync()).Client(factory).CreateNodeAsync();
        var member = (await factory.MemberAsync()).Client(factory);

        var response = await member.PostAsJsonAsync("/groups", new StartGroupRequest("Not Yet", [node.Id]));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("Paid Tier", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task StartGroup_NeedsANameAndAKnownNode()
    {
        var siteAdmin = (await factory.SiteAdminAsync()).Client(factory);
        var node = await siteAdmin.CreateNodeAsync();
        var founder = await factory.MemberAsync();
        await siteAdmin.PutAsync($"/admin/members/{founder.Id}/paid-tier", null);
        var client = founder.Client(factory);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/groups", new StartGroupRequest(" ", [node.Id]))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/groups", new StartGroupRequest("Nowhere", []))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/groups", new StartGroupRequest("Ghost", [Guid.NewGuid()]))).StatusCode);
    }

    [Fact]
    public async Task Guest_CannotStartAGroup()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/groups", new StartGroupRequest("Anon", [Guid.NewGuid()]));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task SiteAdmin_LinksAGroupToAnotherNode_OnceOnly()
    {
        var admin = (await factory.SiteAdminAsync()).Client(factory);
        var group = await admin.CreateGroupAsync();
        var node = await admin.CreateNodeAsync();

        var linked = await admin.PostAsJsonAsync($"/admin/groups/{group.Id}/taxonomy", new LinkTaxonomyNodeRequest(node.Id));
        var again = await admin.PostAsJsonAsync($"/admin/groups/{group.Id}/taxonomy", new LinkTaxonomyNodeRequest(node.Id));
        var unknown = await admin.PostAsJsonAsync($"/admin/groups/{group.Id}/taxonomy", new LinkTaxonomyNodeRequest(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.OK, linked.StatusCode);
        Assert.Contains(node.Id, (await linked.Content.ReadFromJsonAsync<GroupResponse>())!.TaxonomyNodeIds);
        Assert.Contains((await admin.GetFromJsonAsync<List<GroupResponse>>($"/groups?taxonomyNodeId={node.Id}"))!, g => g.Id == group.Id);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
    }

    [Fact]
    public async Task Rename_RejectsAnInvalidName_AndUnknownGroups()
    {
        var admin = (await factory.SiteAdminAsync()).Client(factory);
        var group = await admin.CreateGroupAsync();

        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.PatchAsJsonAsync($"/admin/groups/{group.Id}", new RenameGroupRequest(" "))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.PatchAsJsonAsync($"/admin/groups/{Guid.NewGuid()}", new RenameGroupRequest("Anything"))).StatusCode);
    }

    [Fact]
    public async Task Member_CannotRenameOrLinkGroups()
    {
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        var member = (await factory.MemberAsync()).Client(factory);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await member.PatchAsJsonAsync($"/admin/groups/{group.Id}", new RenameGroupRequest("Mine now"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await member.PostAsJsonAsync($"/admin/groups/{group.Id}/taxonomy", new LinkTaxonomyNodeRequest(Guid.NewGuid()))).StatusCode);
    }

    [Fact]
    public async Task Member_JoinsAndLeaves_MemberCountAndListFollow()
    {
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        var member = await factory.MemberAsync();
        var client = member.Client(factory);

        await client.JoinAsync(group.Id);

        var joined = await client.GetFromJsonAsync<GroupResponse>($"/groups/{group.Id}");
        Assert.Equal(1, joined!.MemberCount);
        Assert.True(joined.IsMember);
        var members = await client.GetFromJsonAsync<List<GroupMemberResponse>>($"/groups/{group.Id}/members");
        Assert.Contains(members!, m => m.Id == member.Id && m.Alias == member.Alias);
        var mine = await client.GetFromJsonAsync<List<GroupResponse>>("/members/me/groups");
        Assert.Contains(mine!, g => g.Id == group.Id);

        var leave = await client.DeleteAsync($"/groups/{group.Id}/memberships/me");

        Assert.Equal(HttpStatusCode.NoContent, leave.StatusCode);
        var left = await client.GetFromJsonAsync<GroupResponse>($"/groups/{group.Id}");
        Assert.Equal(0, left!.MemberCount);
        Assert.False(left.IsMember);
    }

    [Fact]
    public async Task Join_Twice_CountsOnce()
    {
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        var client = (await factory.MemberAsync()).Client(factory);

        await client.JoinAsync(group.Id);
        await client.JoinAsync(group.Id);

        Assert.Equal(1, (await client.GetFromJsonAsync<GroupResponse>($"/groups/{group.Id}"))!.MemberCount);
    }

    [Fact]
    public async Task Guest_CanBrowseButNotJoin()
    {
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        var guest = factory.CreateClient();

        var browse = await guest.GetFromJsonAsync<List<GroupResponse>>($"/groups?taxonomyNodeId={group.TaxonomyNodeIds[0]}");
        var join = await guest.PostAsync($"/groups/{group.Id}/memberships", null);
        var members = await guest.GetAsync($"/groups/{group.Id}/members");

        Assert.Contains(browse!, g => g.Id == group.Id && !g.IsMember);
        Assert.Equal(HttpStatusCode.Unauthorized, join.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, members.StatusCode);
    }

    [Fact]
    public async Task Browse_ReturnsOnlyActiveGroupsByDefault()
    {
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        await using (var db = factory.CreateDbContext())
        {
            await db.Database.ExecuteSqlAsync(
                $"UPDATE photo_group SET status_code = 'dormant', dormant_since = CURRENT_DATE WHERE id = {group.Id}");
        }
        var guest = factory.CreateClient();
        var nodeFilter = $"taxonomyNodeId={group.TaxonomyNodeIds[0]}";

        var active = await guest.GetFromJsonAsync<List<GroupResponse>>($"/groups?{nodeFilter}");
        var all = await guest.GetFromJsonAsync<List<GroupResponse>>($"/groups?{nodeFilter}&includeInactive=true");

        Assert.DoesNotContain(active!, g => g.Id == group.Id);
        Assert.Contains(all!, g => g.Id == group.Id && g.Status == "Dormant");
    }
}
