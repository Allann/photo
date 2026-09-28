using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using photo.Api.Features.Auth;
using photo.Api.Features.Groups;
using photo.Api.Features.Taxonomy;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Taxonomy;

[Collection(PhotoApiCollection.Name)]
public class ReparentProposalEndpointTests(PhotoApiFactory factory)
{
    // ── Helpers ────────────────────────────────────────────────────────────────

    /// <summary>A Paid Tier Member appointed Group Admin of a Group linked to the node.</summary>
    private async Task<(string Token, Guid MemberId)> CreateGroupAdminTokenAsync(Guid nodeId)
    {
        var siteAdmin = (await factory.SiteAdminAsync()).Client(factory);
        var created = await siteAdmin.PostAsJsonAsync("/admin/groups",
            new CreateGroupRequest($"Group {Guid.NewGuid():N}"[..20], [nodeId], null));
        var group = (await created.Content.ReadFromJsonAsync<GroupResponse>())!;
        var admin = await factory.AppointedGroupAdminAsync(group.Id);
        return (admin.Token, admin.Id);
    }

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

    private async Task<TaxonomyNodeResponse> CreateNodeAsync(HttpClient adminClient, string name, Guid? parentId = null)
    {
        // Keep the random part intact: truncating "newparent-{guid}" to 12 chars left only
        // 2 hex digits, so slugs collided (409) often enough to fail runs intermittently.
        var slug = $"{name.ToLowerInvariant()}-{Guid.NewGuid():N}";
        var resp = await adminClient.PostAsJsonAsync("/admin/taxonomy/nodes",
            new CreateTaxonomyNodeRequest(name, slug, parentId));
        return (await resp.Content.ReadFromJsonAsync<TaxonomyNodeResponse>())!;
    }

    // ── POST /taxonomy/nodes/{id}/reparent-proposals ─────────────────────────────

    [Fact]
    public async Task SubmitProposal_GroupAdmin_Returns201WithPendingProposal()
    {
        var adminClient = factory.CreateClient();
        var adminToken = await CreateSiteAdminTokenAsync(adminClient);
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var node = await CreateNodeAsync(adminClient, "Node");
        var newParent = await CreateNodeAsync(adminClient, "NewParent");

        var client = factory.CreateClient();
        var (groupAdminToken, _) = await CreateGroupAdminTokenAsync(node.Id);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", groupAdminToken);

        var response = await client.PostAsJsonAsync($"/taxonomy/nodes/{node.Id}/reparent-proposals",
            new SubmitReparentProposalRequest(newParent.Id, "Better fit here"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ReparentProposalResponse>();
        Assert.NotNull(body);
        Assert.Equal(node.Id, body.NodeId);
        Assert.Equal(newParent.Id, body.ProposedParentId);
        Assert.Equal("Pending", body.Status);
    }

    // ── GET /admin/taxonomy/reparent-proposals ────────────────────────────────────

    [Fact]
    public async Task ListPendingProposals_SiteAdmin_ReturnsSubmittedProposal()
    {
        var adminClient = factory.CreateClient();
        var adminToken = await CreateSiteAdminTokenAsync(adminClient);
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var node = await CreateNodeAsync(adminClient, "Node");
        var newParent = await CreateNodeAsync(adminClient, "NewParent");

        var groupAdminClient = factory.CreateClient();
        var (groupAdminToken, _) = await CreateGroupAdminTokenAsync(node.Id);
        groupAdminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", groupAdminToken);

        var submitResp = await groupAdminClient.PostAsJsonAsync($"/taxonomy/nodes/{node.Id}/reparent-proposals",
            new SubmitReparentProposalRequest(newParent.Id, "Better fit here"));
        var submitted = await submitResp.Content.ReadFromJsonAsync<ReparentProposalResponse>();

        var response = await adminClient.GetAsync("/admin/taxonomy/reparent-proposals");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var proposals = await response.Content.ReadFromJsonAsync<ReparentProposalResponse[]>();
        Assert.NotNull(proposals);
        Assert.Contains(proposals, p => p.Id == submitted!.Id && p.Status == "Pending");
    }

    // ── POST /admin/taxonomy/reparent-proposals/{id}/approve ─────────────────────

    [Fact]
    public async Task ApproveProposal_SiteAdmin_UpdatesNodePathAndReturnsApproved()
    {
        var adminClient = factory.CreateClient();
        var adminToken = await CreateSiteAdminTokenAsync(adminClient);
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var node = await CreateNodeAsync(adminClient, "Node");
        var newParent = await CreateNodeAsync(adminClient, "NewParent");

        var groupAdminClient = factory.CreateClient();
        var (groupAdminToken, _) = await CreateGroupAdminTokenAsync(node.Id);
        groupAdminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", groupAdminToken);

        var submitResp = await groupAdminClient.PostAsJsonAsync($"/taxonomy/nodes/{node.Id}/reparent-proposals",
            new SubmitReparentProposalRequest(newParent.Id, null));
        var submitted = await submitResp.Content.ReadFromJsonAsync<ReparentProposalResponse>();

        var response = await adminClient.PostAsJsonAsync(
            $"/admin/taxonomy/reparent-proposals/{submitted!.Id}/approve",
            new ReviewReparentProposalRequest(null));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ReparentProposalResponse>();
        Assert.NotNull(body);
        Assert.Equal("Approved", body.Status);

        var updatedNode = await adminClient.GetAsync($"/taxonomy/{node.Slug}");
        var updatedNodeBody = await updatedNode.Content.ReadFromJsonAsync<TaxonomyNodeResponse>();
        Assert.Equal(newParent.Id, updatedNodeBody!.ParentId);
        Assert.Equal($"{newParent.Path}/{node.Slug}", updatedNodeBody.Path);
    }

    [Fact]
    public async Task ApproveProposal_UpdatesDescendantPaths()
    {
        var adminClient = factory.CreateClient();
        var adminToken = await CreateSiteAdminTokenAsync(adminClient);
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var node = await CreateNodeAsync(adminClient, "Node");
        var child = await CreateNodeAsync(adminClient, "Child", node.Id);
        var newParent = await CreateNodeAsync(adminClient, "NewParent");

        var groupAdminClient = factory.CreateClient();
        var (groupAdminToken, _) = await CreateGroupAdminTokenAsync(node.Id);
        groupAdminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", groupAdminToken);

        var submitResp = await groupAdminClient.PostAsJsonAsync($"/taxonomy/nodes/{node.Id}/reparent-proposals",
            new SubmitReparentProposalRequest(newParent.Id, null));
        var submitted = await submitResp.Content.ReadFromJsonAsync<ReparentProposalResponse>();

        await adminClient.PostAsJsonAsync(
            $"/admin/taxonomy/reparent-proposals/{submitted!.Id}/approve",
            new ReviewReparentProposalRequest(null));

        var updatedChild = await adminClient.GetAsync($"/taxonomy/{child.Slug}");
        var updatedChildBody = await updatedChild.Content.ReadFromJsonAsync<TaxonomyNodeResponse>();
        Assert.Equal($"{newParent.Path}/{node.Slug}/{child.Slug}", updatedChildBody!.Path);
    }

    [Fact]
    public async Task ApproveProposal_AlreadyApproved_Returns409()
    {
        var adminClient = factory.CreateClient();
        var adminToken = await CreateSiteAdminTokenAsync(adminClient);
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var node = await CreateNodeAsync(adminClient, "Node");
        var newParent = await CreateNodeAsync(adminClient, "NewParent");

        var groupAdminClient = factory.CreateClient();
        var (groupAdminToken, _) = await CreateGroupAdminTokenAsync(node.Id);
        groupAdminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", groupAdminToken);

        var submitResp = await groupAdminClient.PostAsJsonAsync($"/taxonomy/nodes/{node.Id}/reparent-proposals",
            new SubmitReparentProposalRequest(newParent.Id, null));
        var submitted = await submitResp.Content.ReadFromJsonAsync<ReparentProposalResponse>();

        await adminClient.PostAsJsonAsync(
            $"/admin/taxonomy/reparent-proposals/{submitted!.Id}/approve",
            new ReviewReparentProposalRequest(null));

        var secondApprove = await adminClient.PostAsJsonAsync(
            $"/admin/taxonomy/reparent-proposals/{submitted.Id}/approve",
            new ReviewReparentProposalRequest(null));

        Assert.Equal(HttpStatusCode.Conflict, secondApprove.StatusCode);
    }

    // ── POST /admin/taxonomy/reparent-proposals/{id}/reject ──────────────────────

    [Fact]
    public async Task RejectProposal_SiteAdmin_LeavesNodeUnchangedAndReturnsRejected()
    {
        var adminClient = factory.CreateClient();
        var adminToken = await CreateSiteAdminTokenAsync(adminClient);
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var node = await CreateNodeAsync(adminClient, "Node");
        var newParent = await CreateNodeAsync(adminClient, "NewParent");

        var groupAdminClient = factory.CreateClient();
        var (groupAdminToken, _) = await CreateGroupAdminTokenAsync(node.Id);
        groupAdminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", groupAdminToken);

        var submitResp = await groupAdminClient.PostAsJsonAsync($"/taxonomy/nodes/{node.Id}/reparent-proposals",
            new SubmitReparentProposalRequest(newParent.Id, null));
        var submitted = await submitResp.Content.ReadFromJsonAsync<ReparentProposalResponse>();

        var response = await adminClient.PostAsJsonAsync(
            $"/admin/taxonomy/reparent-proposals/{submitted!.Id}/reject",
            new ReviewReparentProposalRequest("Outside approved boundaries"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ReparentProposalResponse>();
        Assert.NotNull(body);
        Assert.Equal("Rejected", body.Status);
        Assert.Equal("Outside approved boundaries", body.ReviewNotes);

        var unchangedNode = await adminClient.GetAsync($"/taxonomy/{node.Slug}");
        var unchangedNodeBody = await unchangedNode.Content.ReadFromJsonAsync<TaxonomyNodeResponse>();
        Assert.Equal(node.ParentId, unchangedNodeBody!.ParentId);
        Assert.Equal(node.Path, unchangedNodeBody.Path);
    }

    [Fact]
    public async Task RejectProposal_AlreadyRejected_Returns409()
    {
        var adminClient = factory.CreateClient();
        var adminToken = await CreateSiteAdminTokenAsync(adminClient);
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var node = await CreateNodeAsync(adminClient, "Node");
        var newParent = await CreateNodeAsync(adminClient, "NewParent");

        var groupAdminClient = factory.CreateClient();
        var (groupAdminToken, _) = await CreateGroupAdminTokenAsync(node.Id);
        groupAdminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", groupAdminToken);

        var submitResp = await groupAdminClient.PostAsJsonAsync($"/taxonomy/nodes/{node.Id}/reparent-proposals",
            new SubmitReparentProposalRequest(newParent.Id, null));
        var submitted = await submitResp.Content.ReadFromJsonAsync<ReparentProposalResponse>();

        await adminClient.PostAsJsonAsync(
            $"/admin/taxonomy/reparent-proposals/{submitted!.Id}/reject",
            new ReviewReparentProposalRequest(null));

        var secondReject = await adminClient.PostAsJsonAsync(
            $"/admin/taxonomy/reparent-proposals/{submitted.Id}/reject",
            new ReviewReparentProposalRequest(null));

        Assert.Equal(HttpStatusCode.Conflict, secondReject.StatusCode);
    }

    // ── Who may propose, and what ────────────────────────────────────────────────

    private async Task<HttpClient> SiteAdminClientAsync()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await CreateSiteAdminTokenAsync(client));
        return client;
    }

    private HttpClient ClientFor(string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    [Fact]
    public async Task SubmitProposal_GroupAdminOfAGroupNotOnTheNode_Returns403()
    {
        var adminClient = await SiteAdminClientAsync();
        var node = await CreateNodeAsync(adminClient, "Node");
        var elsewhere = await CreateNodeAsync(adminClient, "Elsewhere");
        var newParent = await CreateNodeAsync(adminClient, "NewParent");
        var (token, _) = await CreateGroupAdminTokenAsync(elsewhere.Id);

        var response = await ClientFor(token).PostAsJsonAsync($"/taxonomy/nodes/{node.Id}/reparent-proposals",
            new SubmitReparentProposalRequest(newParent.Id, "Better fit here"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task SubmitProposal_FormerGroupAdminWhosePaidTierEnded_Returns403()
    {
        var adminClient = await SiteAdminClientAsync();
        var node = await CreateNodeAsync(adminClient, "Node");
        var newParent = await CreateNodeAsync(adminClient, "NewParent");
        var (token, memberId) = await CreateGroupAdminTokenAsync(node.Id);
        await adminClient.DeleteAsync($"/admin/members/{memberId}/paid-tier");

        var response = await ClientFor(token).PostAsJsonAsync($"/taxonomy/nodes/{node.Id}/reparent-proposals",
            new SubmitReparentProposalRequest(newParent.Id, "Better fit here"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task SubmitProposal_PlainMember_Returns403()
    {
        var adminClient = await SiteAdminClientAsync();
        var node = await CreateNodeAsync(adminClient, "Node");
        var newParent = await CreateNodeAsync(adminClient, "NewParent");
        var member = await factory.MemberAsync();

        var response = await ClientFor(member.Token).PostAsJsonAsync($"/taxonomy/nodes/{node.Id}/reparent-proposals",
            new SubmitReparentProposalRequest(newParent.Id, "Better fit here"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task SubmitProposal_UnderItsOwnDescendant_Returns400()
    {
        var adminClient = await SiteAdminClientAsync();
        var node = await CreateNodeAsync(adminClient, "Node");
        var child = await CreateNodeAsync(adminClient, "Child", node.Id);
        var (token, _) = await CreateGroupAdminTokenAsync(node.Id);
        var client = ClientFor(token);

        var underChild = await client.PostAsJsonAsync($"/taxonomy/nodes/{node.Id}/reparent-proposals",
            new SubmitReparentProposalRequest(child.Id, "Loop"));
        var underItself = await client.PostAsJsonAsync($"/taxonomy/nodes/{node.Id}/reparent-proposals",
            new SubmitReparentProposalRequest(node.Id, "Loop"));

        Assert.Equal(HttpStatusCode.BadRequest, underChild.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, underItself.StatusCode);
    }
}
