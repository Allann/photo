using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.Critique;
using photo.Api.Features.Groups;
using photo.Api.Features.Posts;
using photo.Tests.Fixtures;
using Xunit;

namespace photo.Tests.Features.Critiques;

[Collection(PhotoApiCollection.Name)]
public class CritiqueTests(PhotoApiFactory factory)
{
    private async Task<(GroupResponse Group, HttpClient Author, PostResponse Post)> PostAsync(
        bool critiqueRequested = true, bool ownerApproved = true)
    {
        var group = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        var author = (await factory.MemberAsync()).Client(factory);
        await author.JoinAsync(group.Id);
        var work = await author.ShareWorkAsync();
        var response = await author.PostAsJsonAsync($"/groups/{group.Id}/posts",
            new CreatePostRequest(work.Id, null, ownerApproved, critiqueRequested));
        return (group, author, (await response.Content.ReadFromJsonAsync<PostResponse>())!);
    }

    [Fact]
    public async Task Criteria_DefaultToTheGlossarySet()
    {
        var criteria = await factory.CreateClient().GetFromJsonAsync<List<CriterionResponse>>("/critique-criteria");

        Assert.Contains(criteria!, c => c is { Code: "exposure", Label: "Exposure", Type: "technical" });
        Assert.Contains(criteria!, c => c is { Code: "storytelling_subject", Label: "Storytelling / Subject", Type: "subjective" });
        Assert.Equal(criteria!.OrderBy(c => c.SortOrder).Select(c => c.Code), criteria!.Select(c => c.Code));
    }

    [Fact]
    public async Task Member_SubmitsCritique_OnRequestedPost()
    {
        var (_, _, post) = await PostAsync();
        var critic = await factory.MemberAsync();

        var response = await critic.Client(factory).CritiqueAsync(post.Id, text: "Lovely light; the horizon is tilted.");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var critique = (await response.Content.ReadFromJsonAsync<CritiqueResponse>())!;
        Assert.Equal(critic.Id, critique.CriticId);
        Assert.Equal("Lovely light; the horizon is tilted.", critique.Text);
        Assert.Contains(critique.Scores, s => s is { Criterion: "exposure", Type: "technical", Score: 7 });
        Assert.Contains(critique.Scores, s => s is { Criterion: "composition", Type: "subjective", Score: 7 });
    }

    [Fact]
    public async Task Critique_WithoutText_IsAccepted()
    {
        var (_, _, post) = await PostAsync();

        var response = await (await factory.MemberAsync()).Client(factory).CritiqueAsync(post.Id);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Null((await response.Content.ReadFromJsonAsync<CritiqueResponse>())!.Text);
    }

    [Fact]
    public async Task Critique_OnPostWithoutCritiqueRequest_Returns422()
    {
        var (_, _, post) = await PostAsync(critiqueRequested: false);

        var response = await (await factory.MemberAsync()).Client(factory).CritiqueAsync(post.Id);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Author_CannotCritiqueOwnPost()
    {
        var (_, author, post) = await PostAsync();

        var response = await author.CritiqueAsync(post.Id);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(11)]
    public async Task OutOfRangeScore_Returns400(int score)
    {
        var (_, _, post) = await PostAsync();

        var response = await (await factory.MemberAsync()).Client(factory)
            .CritiqueAsync(post.Id, code => code == "impact" ? score : 5);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task MissingCriterion_Returns400()
    {
        var (_, _, post) = await PostAsync();
        var critic = (await factory.MemberAsync()).Client(factory);
        var full = await critic.FullCritiqueAsync();

        var response = await critic.PostAsJsonAsync($"/posts/{post.Id}/critiques", full with { Scores = full.Scores.Skip(1).ToList() });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UnknownCriterion_Returns400()
    {
        var (_, _, post) = await PostAsync();
        var critic = (await factory.MemberAsync()).Client(factory);
        var full = await critic.FullCritiqueAsync();

        var response = await critic.PostAsJsonAsync($"/posts/{post.Id}/critiques",
            full with { Scores = [.. full.Scores.Skip(1), new ScoreRequest("vibes", 5)] });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SecondCritique_BySameMember_Returns409()
    {
        var (_, _, post) = await PostAsync();
        var critic = (await factory.MemberAsync()).Client(factory);
        await critic.CritiqueAsync(post.Id);

        var second = await critic.CritiqueAsync(post.Id, _ => 2);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var list = await critic.GetFromJsonAsync<List<CritiqueResponse>>($"/posts/{post.Id}/critiques");
        Assert.Single(list!);
    }

    [Fact]
    public async Task Guest_CannotSubmit()
    {
        var (_, _, post) = await PostAsync();

        var response = await factory.CreateClient().PostAsJsonAsync($"/posts/{post.Id}/critiques",
            new SubmitCritiqueRequest([new ScoreRequest("exposure", 5)], null));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task List_ShowsEveryCritiqueWithScoresAndText()
    {
        var (_, _, post) = await PostAsync();
        var first = await factory.MemberAsync();
        var second = await factory.MemberAsync();
        await first.Client(factory).CritiqueAsync(post.Id, text: "Strong subject.");
        await second.Client(factory).CritiqueAsync(post.Id, _ => 4);

        var list = (await factory.CreateClient().GetFromJsonAsync<List<CritiqueResponse>>($"/posts/{post.Id}/critiques"))!;

        Assert.Equal([first.Id, second.Id], list.Select(c => c.CriticId));
        Assert.Equal("Strong subject.", list[0].Text);
        Assert.All(list[1].Scores, s => Assert.Equal(4, s.Score));
        var reloaded = await factory.CreateClient().GetFromJsonAsync<PostResponse>($"/posts/{post.Id}");
        Assert.Equal(2, reloaded!.CritiqueCount);
    }

    [Fact]
    public async Task Aggregate_IsMeanPerCriterion()
    {
        var (_, _, post) = await PostAsync();
        await (await factory.MemberAsync()).Client(factory).CritiqueAsync(post.Id, code => code == "exposure" ? 4 : 6);
        await (await factory.MemberAsync()).Client(factory).CritiqueAsync(post.Id, code => code == "exposure" ? 7 : 6);
        await (await factory.MemberAsync()).Client(factory).CritiqueAsync(post.Id, code => code == "exposure" ? 10 : 9);

        var aggregate = await factory.CreateClient().GetFromJsonAsync<CritiqueAggregateResponse>($"/posts/{post.Id}/critiques/aggregate");

        Assert.Equal(3, aggregate!.CritiqueCount);
        var exposure = aggregate.Criteria.Single(c => c.Criterion == "exposure");
        Assert.Equal(7.0, exposure.Mean);
        Assert.Equal(3, exposure.Count);
        Assert.Equal(7.0, aggregate.Criteria.Single(c => c.Criterion == "light").Mean);
    }

    [Fact]
    public async Task Aggregate_RoundsToTwoDecimals()
    {
        var (_, _, post) = await PostAsync();
        await (await factory.MemberAsync()).Client(factory).CritiqueAsync(post.Id, _ => 7);
        await (await factory.MemberAsync()).Client(factory).CritiqueAsync(post.Id, _ => 7);
        await (await factory.MemberAsync()).Client(factory).CritiqueAsync(post.Id, _ => 8);

        var aggregate = await factory.CreateClient().GetFromJsonAsync<CritiqueAggregateResponse>($"/posts/{post.Id}/critiques/aggregate");

        Assert.Equal(7.33, aggregate!.Criteria.First().Mean);
    }

    [Fact]
    public async Task Aggregate_WithNoCritiques_IsEmpty()
    {
        var (_, _, post) = await PostAsync();

        var aggregate = await factory.CreateClient().GetFromJsonAsync<CritiqueAggregateResponse>($"/posts/{post.Id}/critiques/aggregate");

        Assert.Equal(0, aggregate!.CritiqueCount);
        Assert.Empty(aggregate.Criteria);
    }

    [Fact]
    public async Task Guest_CannotSeeCritiquesOfUnapprovedPost()
    {
        var (_, _, post) = await PostAsync(ownerApproved: false);

        var response = await factory.CreateClient().GetAsync($"/posts/{post.Id}/critiques");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GroupAdmin_RemovesCritique_FromPostInTheirGroup()
    {
        var (group, _, post) = await PostAsync();
        var created = await (await (await factory.MemberAsync()).Client(factory).CritiqueAsync(post.Id))
            .Content.ReadFromJsonAsync<CritiqueResponse>();
        var admin = (await factory.AppointedGroupAdminAsync(group.Id)).Client(factory);

        var response = await admin.DeleteAsync($"/admin/groups/{group.Id}/posts/{post.Id}/critiques/{created!.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var list = await admin.GetFromJsonAsync<List<CritiqueResponse>>($"/posts/{post.Id}/critiques");
        Assert.Empty(list!);
    }

    [Fact]
    public async Task GroupAdmin_OfAnotherGroup_CannotRemoveCritique()
    {
        var (group, _, post) = await PostAsync();
        var created = await (await (await factory.MemberAsync()).Client(factory).CritiqueAsync(post.Id))
            .Content.ReadFromJsonAsync<CritiqueResponse>();
        var otherGroup = await (await factory.SiteAdminAsync()).Client(factory).CreateGroupAsync();
        var admin = (await factory.AppointedGroupAdminAsync(otherGroup.Id)).Client(factory);
        await admin.JoinAsync(group.Id);

        var response = await admin.DeleteAsync($"/admin/groups/{group.Id}/posts/{post.Id}/critiques/{created!.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Member_CannotRemoveCritique()
    {
        var (group, author, post) = await PostAsync();
        var created = await (await (await factory.MemberAsync()).Client(factory).CritiqueAsync(post.Id))
            .Content.ReadFromJsonAsync<CritiqueResponse>();

        var response = await author.DeleteAsync($"/admin/groups/{group.Id}/posts/{post.Id}/critiques/{created!.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RemovingCritique_FromWrongGroup_Returns404()
    {
        var (_, _, post) = await PostAsync();
        var created = await (await (await factory.MemberAsync()).Client(factory).CritiqueAsync(post.Id))
            .Content.ReadFromJsonAsync<CritiqueResponse>();
        var siteAdmin = (await factory.SiteAdminAsync()).Client(factory);
        var otherGroup = await siteAdmin.CreateGroupAsync();

        var response = await siteAdmin.DeleteAsync($"/admin/groups/{otherGroup.Id}/posts/{post.Id}/critiques/{created!.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
