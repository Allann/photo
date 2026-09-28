using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.Critique;
using photo.Api.Features.Posts;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Critiques;

[Collection(PhotoApiCollection.Name)]
public class CritiqueCriteriaTests(PhotoApiFactory factory)
{
    private static string UniqueCode() => $"t_{Guid.NewGuid():N}"[..14];

    private async Task<HttpClient> SiteAdminAsync() => (await factory.SiteAdminAsync()).Client(factory);

    private static async Task<CriterionResponse> AddAsync(HttpClient admin, string code, string type = "subjective", int sortOrder = 100)
    {
        var response = await admin.PostAsJsonAsync("/admin/critique-criteria", new CreateCriterionRequest(code, "Behaviour / Moment", type, sortOrder));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CriterionResponse>())!;
    }

    private async Task<Guid> CritiqueRequestedPostAsync()
    {
        var admin = await SiteAdminAsync();
        var group = await admin.CreateGroupAsync();
        var author = (await factory.MemberAsync()).Client(factory);
        await author.JoinAsync(group.Id);
        var work = await author.ShareWorkAsync();
        var response = await author.PostAsJsonAsync($"/groups/{group.Id}/posts", new CreatePostRequest(work.Id, null, true, true));
        return (await response.Content.ReadFromJsonAsync<PostResponse>())!.Id;
    }

    [Fact]
    public async Task SiteAdmin_ListsCriteria()
    {
        var criteria = await (await SiteAdminAsync()).GetFromJsonAsync<List<CriterionResponse>>("/admin/critique-criteria");

        Assert.Contains(criteria!, c => c.Code == "exposure");
    }

    [Fact]
    public async Task AddedCriterion_IsRequiredInSubsequentCritiques()
    {
        var admin = await SiteAdminAsync();
        var postId = await CritiqueRequestedPostAsync();
        var critic = (await factory.MemberAsync()).Client(factory);
        var before = await critic.FullCritiqueAsync();

        var code = UniqueCode();
        await AddAsync(admin, code);

        var stale = await critic.PostAsJsonAsync($"/posts/{postId}/critiques", before);
        Assert.Equal(HttpStatusCode.BadRequest, stale.StatusCode);

        var current = await critic.CritiqueAsync(postId, c => c == code ? 9 : 5);
        Assert.Equal(HttpStatusCode.Created, current.StatusCode);
        var critique = await current.Content.ReadFromJsonAsync<CritiqueResponse>();
        Assert.Contains(critique!.Scores, s => s.Criterion == code && s.Score == 9 && s.Label == "Behaviour / Moment");
    }

    [Fact]
    public async Task DuplicateCode_Returns409()
    {
        var admin = await SiteAdminAsync();

        var response = await admin.PostAsJsonAsync("/admin/critique-criteria", new CreateCriterionRequest("exposure", "Exposure again", "technical", 1));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Theory]
    [InlineData("Bad Code", "technical")]
    [InlineData("valid_code", "aesthetic")]
    public async Task InvalidCriterion_Returns400(string code, string type)
    {
        var response = await (await SiteAdminAsync()).PostAsJsonAsync("/admin/critique-criteria", new CreateCriterionRequest(code, "Label", type, 1));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SiteAdmin_UpdatesLabelAndSortOrder()
    {
        var admin = await SiteAdminAsync();
        var code = UniqueCode();
        await AddAsync(admin, code);

        var response = await admin.PatchAsJsonAsync($"/admin/critique-criteria/{code}", new UpdateCriterionRequest("Behaviour", 42));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var criteria = await factory.CreateClient().GetFromJsonAsync<List<CriterionResponse>>("/critique-criteria");
        Assert.Contains(criteria!, c => c is { Label: "Behaviour", SortOrder: 42 } && c.Code == code);
    }

    [Fact]
    public async Task UpdatingLabel_DoesNotChangeExistingScores()
    {
        var admin = await SiteAdminAsync();
        var code = UniqueCode();
        await AddAsync(admin, code);
        var postId = await CritiqueRequestedPostAsync();
        await (await factory.MemberAsync()).Client(factory).CritiqueAsync(postId, c => c == code ? 3 : 5);

        await admin.PatchAsJsonAsync($"/admin/critique-criteria/{code}", new UpdateCriterionRequest("Moment", null));

        var list = await admin.GetFromJsonAsync<List<CritiqueResponse>>($"/posts/{postId}/critiques");
        Assert.Contains(list!.Single().Scores, s => s.Criterion == code && s.Score == 3);
    }

    [Fact]
    public async Task ChangingCode_IsRejected()
    {
        var admin = await SiteAdminAsync();
        var code = UniqueCode();
        await AddAsync(admin, code);

        var response = await admin.PatchAsJsonAsync($"/admin/critique-criteria/{code}", new UpdateCriterionRequest(null, null, Code: "renamed"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var criteria = await admin.GetFromJsonAsync<List<CriterionResponse>>("/admin/critique-criteria");
        Assert.Contains(criteria!, c => c.Code == code);
    }

    [Fact]
    public async Task UpdatingMissingCriterion_Returns404()
    {
        var response = await (await SiteAdminAsync()).PatchAsJsonAsync("/admin/critique-criteria/nope_nope", new UpdateCriterionRequest("x", null));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task UnscoredCriterion_CanBeDeleted()
    {
        var admin = await SiteAdminAsync();
        var code = UniqueCode();
        await AddAsync(admin, code);

        var response = await admin.DeleteAsync($"/admin/critique-criteria/{code}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var criteria = await admin.GetFromJsonAsync<List<CriterionResponse>>("/admin/critique-criteria");
        Assert.DoesNotContain(criteria!, c => c.Code == code);
    }

    [Fact]
    public async Task ScoredCriterion_CannotBeDeleted()
    {
        var admin = await SiteAdminAsync();
        var code = UniqueCode();
        await AddAsync(admin, code);
        var postId = await CritiqueRequestedPostAsync();
        await (await factory.MemberAsync()).Client(factory).CritiqueAsync(postId);

        var response = await admin.DeleteAsync($"/admin/critique-criteria/{code}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var criteria = await admin.GetFromJsonAsync<List<CriterionResponse>>("/admin/critique-criteria");
        Assert.Contains(criteria!, c => c.Code == code);
    }

    [Fact]
    public async Task NonAdmins_Get403_OnEveryAdminEndpoint()
    {
        var member = (await factory.MemberAsync()).Client(factory);

        var responses = new[]
        {
            await member.GetAsync("/admin/critique-criteria"),
            await member.PostAsJsonAsync("/admin/critique-criteria", new CreateCriterionRequest(UniqueCode(), "x", "technical", 1)),
            await member.PatchAsJsonAsync("/admin/critique-criteria/exposure", new UpdateCriterionRequest("x", null)),
            await member.DeleteAsync("/admin/critique-criteria/exposure"),
        };

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
    }
}
