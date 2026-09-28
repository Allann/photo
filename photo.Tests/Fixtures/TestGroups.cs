using System.Net.Http.Json;
using photo.Api.Features.Groups;
using photo.Api.Features.Taxonomy;
using Xunit;

namespace photo.Tests.Fixtures;

internal static class TestGroups
{
    public static async Task<TaxonomyNodeResponse> CreateNodeAsync(this HttpClient siteAdmin)
    {
        var slug = $"n-{Guid.NewGuid():N}"[..14];
        var response = await siteAdmin.PostAsJsonAsync("/admin/taxonomy/nodes", new CreateTaxonomyNodeRequest($"Node {slug}", slug, null));
        Assert.True(response.IsSuccessStatusCode, $"Create node failed [{response.StatusCode}]");
        return (await response.Content.ReadFromJsonAsync<TaxonomyNodeResponse>())!;
    }

    public static async Task<GroupResponse> CreateGroupAsync(this HttpClient siteAdmin, string? name = null)
    {
        var node = await siteAdmin.CreateNodeAsync();
        var response = await siteAdmin.PostAsJsonAsync("/admin/groups",
            new CreateGroupRequest(name ?? $"Group {Guid.NewGuid():N}"[..20], [node.Id], null));
        Assert.True(response.IsSuccessStatusCode, $"Create group failed [{response.StatusCode}]: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<GroupResponse>())!;
    }

    public static async Task JoinAsync(this HttpClient member, Guid groupId)
    {
        var response = await member.PostAsync($"/groups/{groupId}/memberships", null);
        Assert.True(response.IsSuccessStatusCode, $"Join failed [{response.StatusCode}]");
    }

    /// <summary>A Paid Tier Member the Site Admin has appointed Group Admin of the given Group.</summary>
    public static async Task<TestMember> AppointedGroupAdminAsync(this PhotoApiFactory factory, Guid groupId)
    {
        var siteAdmin = (await factory.SiteAdminAsync()).Client(factory);
        var member = await factory.MemberAsync();
        await siteAdmin.PutAsync($"/admin/members/{member.Id}/paid-tier", null);
        var response = await siteAdmin.PutAsync($"/admin/groups/{groupId}/admins/{member.Id}", null);
        Assert.True(response.IsSuccessStatusCode, $"Appoint failed [{response.StatusCode}]: {await response.Content.ReadAsStringAsync()}");
        return member;
    }
}
