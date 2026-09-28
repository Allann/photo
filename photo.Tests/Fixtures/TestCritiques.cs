using System.Net.Http.Json;
using photo.Api.Features.Critique;

namespace photo.Tests.Fixtures;

internal static class TestCritiques
{
    /// <summary>A request scoring every current criterion, using <paramref name="scoreFor"/> (default 7).</summary>
    public static async Task<SubmitCritiqueRequest> FullCritiqueAsync(
        this HttpClient client, Func<string, int>? scoreFor = null, string? text = null)
    {
        var criteria = await client.GetFromJsonAsync<List<CriterionResponse>>("/critique-criteria");
        return new SubmitCritiqueRequest(criteria!.Select(c => new ScoreRequest(c.Code, scoreFor?.Invoke(c.Code) ?? 7)).ToList(), text);
    }

    public static async Task<HttpResponseMessage> CritiqueAsync(
        this HttpClient client, Guid postId, Func<string, int>? scoreFor = null, string? text = null) =>
        await client.PostAsJsonAsync($"/posts/{postId}/critiques", await client.FullCritiqueAsync(scoreFor, text));
}
