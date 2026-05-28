using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using photo.Api.Features.Auth;
using photo.Api.Features.Taxonomy;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Taxonomy;

[Collection(PhotoApiCollection.Name)]
public class TaxonomyEndpointTests(PhotoApiFactory factory)
{
    // ── Helpers ────────────────────────────────────────────────────────────────

    private async Task<string> CreateSiteAdminTokenAsync(HttpClient client)
    {
        var email = $"admin-{Guid.NewGuid():N}@example.com";
        var alias = $"SA{Guid.NewGuid():N}"[..18];

        var reg = await client.PostAsJsonAsync("/auth/register",
            new RegisterRequest(email, alias, "P@ssword1!"));
        var profile = await reg.Content.ReadFromJsonAsync<MemberProfileResponse>();
        await factory.AssignSiteAdminRoleAsync(profile!.Id);

        var loginResp = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "P@ssword1!"));
        var token = await loginResp.Content.ReadFromJsonAsync<TokenResponse>(
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        return token!.AccessToken;
    }

    private async Task<string> CreateMemberTokenAsync(HttpClient client)
    {
        var email = $"member-{Guid.NewGuid():N}@example.com";
        var alias = $"MB{Guid.NewGuid():N}"[..18];

        await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, alias, "P@ssword1!"));
        var loginResp = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "P@ssword1!"));
        var token = await loginResp.Content.ReadFromJsonAsync<TokenResponse>(
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        return token!.AccessToken;
    }

    // ── POST /admin/taxonomy/nodes ─────────────────────────────────────────────

    [Fact]
    public async Task CreateNode_SiteAdmin_RootNode_Returns201WithCorrectPath()
    {
        var client = factory.CreateClient();
        var token = await CreateSiteAdminTokenAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var slug = $"geo-{Guid.NewGuid():N}"[..12];
        var response = await client.PostAsJsonAsync("/admin/taxonomy/nodes",
            new CreateTaxonomyNodeRequest("Geography", slug, null));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<TaxonomyNodeResponse>();
        Assert.NotNull(body);
        Assert.NotEqual(Guid.Empty, body.Id);
        Assert.Equal("Geography", body.Name);
        Assert.Equal(slug, body.Slug);
        Assert.Equal($"/{slug}", body.Path);
        Assert.Null(body.ParentId);
    }

    [Fact]
    public async Task CreateNode_SiteAdmin_ChildNode_PathIncludesParent()
    {
        var client = factory.CreateClient();
        var token = await CreateSiteAdminTokenAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var parentSlug = $"aus-{Guid.NewGuid():N}"[..10];
        var parentResp = await client.PostAsJsonAsync("/admin/taxonomy/nodes",
            new CreateTaxonomyNodeRequest("Australia", parentSlug, null));
        var parent = await parentResp.Content.ReadFromJsonAsync<TaxonomyNodeResponse>();

        var childSlug = $"qld-{Guid.NewGuid():N}"[..10];
        var response = await client.PostAsJsonAsync("/admin/taxonomy/nodes",
            new CreateTaxonomyNodeRequest("Queensland", childSlug, parent!.Id));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var child = await response.Content.ReadFromJsonAsync<TaxonomyNodeResponse>();
        Assert.NotNull(child);
        Assert.Equal($"/{parentSlug}/{childSlug}", child.Path);
        Assert.Equal(parent.Id, child.ParentId);
    }

    [Fact]
    public async Task CreateNode_DuplicateSlug_Returns409()
    {
        var client = factory.CreateClient();
        var token = await CreateSiteAdminTokenAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var slug = $"dup-{Guid.NewGuid():N}"[..12];
        await client.PostAsJsonAsync("/admin/taxonomy/nodes",
            new CreateTaxonomyNodeRequest("First", slug, null));

        var response = await client.PostAsJsonAsync("/admin/taxonomy/nodes",
            new CreateTaxonomyNodeRequest("Second", slug, null));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task CreateNode_MemberRole_Returns403()
    {
        var client = factory.CreateClient();
        var token = await CreateMemberTokenAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.PostAsJsonAsync("/admin/taxonomy/nodes",
            new CreateTaxonomyNodeRequest("Forbidden", "forbidden-node", null));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CreateNode_Unauthenticated_Returns401()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/admin/taxonomy/nodes",
            new CreateTaxonomyNodeRequest("Unauthorized", "unauth-node", null));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ── GET /taxonomy ──────────────────────────────────────────────────────────

    [Fact]
    public async Task GetTaxonomy_Unauthenticated_ReturnsAllRootNodes()
    {
        // Seed via admin
        var adminClient = factory.CreateClient();
        var token = await CreateSiteAdminTokenAsync(adminClient);
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var rootSlug = $"root-{Guid.NewGuid():N}"[..12];
        var rootResp = await adminClient.PostAsJsonAsync("/admin/taxonomy/nodes",
            new CreateTaxonomyNodeRequest("Root Node", rootSlug, null));
        var root = await rootResp.Content.ReadFromJsonAsync<TaxonomyNodeResponse>();

        var childSlug = $"child-{Guid.NewGuid():N}"[..12];
        await adminClient.PostAsJsonAsync("/admin/taxonomy/nodes",
            new CreateTaxonomyNodeRequest("Child Node", childSlug, root!.Id));

        // Browse without auth
        var publicClient = factory.CreateClient();
        var response = await publicClient.GetAsync("/taxonomy");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var nodes = await response.Content.ReadFromJsonAsync<TaxonomyNodeResponse[]>();
        Assert.NotNull(nodes);
        Assert.Contains(nodes, n => n.Slug == rootSlug);
    }

    // ── GET /taxonomy/{slug} ───────────────────────────────────────────────────

    [Fact]
    public async Task GetTaxonomyBySlug_ReturnsNodeWithChildren()
    {
        var adminClient = factory.CreateClient();
        var token = await CreateSiteAdminTokenAsync(adminClient);
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var parentSlug = $"par-{Guid.NewGuid():N}"[..12];
        var parentResp = await adminClient.PostAsJsonAsync("/admin/taxonomy/nodes",
            new CreateTaxonomyNodeRequest("Parent", parentSlug, null));
        var parent = await parentResp.Content.ReadFromJsonAsync<TaxonomyNodeResponse>();

        var childSlug = $"ch-{Guid.NewGuid():N}"[..12];
        await adminClient.PostAsJsonAsync("/admin/taxonomy/nodes",
            new CreateTaxonomyNodeRequest("Child", childSlug, parent!.Id));

        var publicClient = factory.CreateClient();
        var response = await publicClient.GetAsync($"/taxonomy/{parentSlug}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var node = await response.Content.ReadFromJsonAsync<TaxonomyNodeResponse>();
        Assert.NotNull(node);
        Assert.Equal(parentSlug, node.Slug);
        Assert.Single(node.Children, c => c.Slug == childSlug);
    }

    [Fact]
    public async Task GetTaxonomyBySlug_UnknownSlug_Returns404()
    {
        var client = factory.CreateClient();
        var response = await client.GetAsync("/taxonomy/this-slug-does-not-exist-xyz");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
