using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.Groups;
using photo.Api.Features.Posts;
using photo.Api.Features.Taxonomy;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Posts;

[Collection(PhotoApiCollection.Name)]
public class TaxonomyFeedTests(PhotoApiFactory factory)
{
    private static string Slug(string name) => $"{name}-{Guid.NewGuid():N}"[..(name.Length + 9)];

    private static async Task<TaxonomyNodeResponse> NodeAsync(HttpClient siteAdmin, string name, Guid? parentId = null)
    {
        var response = await siteAdmin.PostAsJsonAsync("/admin/taxonomy/nodes", new CreateTaxonomyNodeRequest(name, Slug(name.ToLowerInvariant()), parentId));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<TaxonomyNodeResponse>())!;
    }

    private static async Task<GroupResponse> GroupAsync(HttpClient siteAdmin, params Guid[] nodeIds)
    {
        var response = await siteAdmin.PostAsJsonAsync("/admin/groups", new CreateGroupRequest($"Group {Guid.NewGuid():N}"[..20], nodeIds, null));
        return (await response.Content.ReadFromJsonAsync<GroupResponse>())!;
    }

    private async Task<PostResponse> PostInAsync(Guid groupId, bool ownerApproved = true)
    {
        var member = (await factory.MemberAsync()).Client(factory);
        await member.JoinAsync(groupId);
        var work = await member.ShareWorkAsync();
        var response = await member.PostAsJsonAsync($"/groups/{groupId}/posts", new CreatePostRequest(work.Id, null, ownerApproved, false));
        return (await response.Content.ReadFromJsonAsync<PostResponse>())!;
    }

    private async Task<TaxonomyFeedResponse> FeedAsync(TaxonomyNodeResponse node, HttpClient? client = null, string query = "") =>
        (await (client ?? factory.CreateClient()).GetFromJsonAsync<TaxonomyFeedResponse>($"/taxonomy/{node.Slug}/feed{query}"))!;

    [Fact]
    public async Task PostsRollUpToEveryAncestor_ThroughNodesWithoutGroups()
    {
        var siteAdmin = (await factory.SiteAdminAsync()).Client(factory);
        var australia = await NodeAsync(siteAdmin, "Australia");
        var queensland = await NodeAsync(siteAdmin, "Queensland", australia.Id);
        var seQld = await NodeAsync(siteAdmin, "Seqld", queensland.Id);
        var ipswich = await NodeAsync(siteAdmin, "Ipswich", seQld.Id);
        var goldCoast = await NodeAsync(siteAdmin, "Goldcoast", seQld.Id);
        var club = await GroupAsync(siteAdmin, ipswich.Id);

        var post = await PostInAsync(club.Id);

        foreach (var ancestor in new[] { ipswich, seQld, queensland, australia })
            Assert.Contains((await FeedAsync(ancestor)).Posts, p => p.Id == post.Id);
        Assert.DoesNotContain((await FeedAsync(goldCoast)).Posts, p => p.Id == post.Id);
    }

    [Fact]
    public async Task AGroupOnTwoTrees_RollsUpThroughBoth()
    {
        var siteAdmin = (await factory.SiteAdminAsync()).Client(factory);
        var queensland = await NodeAsync(siteAdmin, "Queensland");
        var goldCoast = await NodeAsync(siteAdmin, "Goldcoast", queensland.Id);
        var wildlife = await NodeAsync(siteAdmin, "Wildlife");
        var birds = await NodeAsync(siteAdmin, "Birds", wildlife.Id);
        var group = await GroupAsync(siteAdmin, goldCoast.Id, birds.Id);

        var post = await PostInAsync(group.Id);

        Assert.Contains((await FeedAsync(queensland)).Posts, p => p.Id == post.Id);
        Assert.Contains((await FeedAsync(wildlife)).Posts, p => p.Id == post.Id);
        Assert.Single((await FeedAsync(wildlife)).Posts, p => p.Id == post.Id);
    }

    [Fact]
    public async Task Guests_SeeOnlyOwnerApprovedPosts()
    {
        var siteAdmin = (await factory.SiteAdminAsync()).Client(factory);
        var region = await NodeAsync(siteAdmin, "Region");
        var town = await NodeAsync(siteAdmin, "Town", region.Id);
        var group = await GroupAsync(siteAdmin, town.Id);
        var approved = await PostInAsync(group.Id, ownerApproved: true);
        var membersOnly = await PostInAsync(group.Id, ownerApproved: false);

        var guest = await FeedAsync(region);
        var member = await FeedAsync(region, (await factory.MemberAsync()).Client(factory));

        Assert.Equal([approved.Id], guest.Posts.Select(p => p.Id));
        Assert.Equal([membersOnly.Id, approved.Id], member.Posts.Select(p => p.Id));
    }

    [Fact]
    public async Task Feed_IsPaginated_NewestFirst()
    {
        var siteAdmin = (await factory.SiteAdminAsync()).Client(factory);
        var region = await NodeAsync(siteAdmin, "Region");
        var group = await GroupAsync(siteAdmin, region.Id);
        var first = await PostInAsync(group.Id);
        var second = await PostInAsync(group.Id);
        var third = await PostInAsync(group.Id);

        var page1 = await FeedAsync(region, query: "?page=1&pageSize=2");
        var page2 = await FeedAsync(region, query: "?page=2&pageSize=2");

        Assert.Equal(3, page1.Total);
        Assert.Equal([third.Id, second.Id], page1.Posts.Select(p => p.Id));
        Assert.Equal([first.Id], page2.Posts.Select(p => p.Id));
    }

    [Fact]
    public async Task UnknownNode_Returns404()
    {
        var response = await factory.CreateClient().GetAsync($"/taxonomy/nope-{Guid.NewGuid():N}/feed");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
