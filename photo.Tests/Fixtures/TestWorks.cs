using System.Net.Http.Json;
using photo.Api.Features.Works;
using Xunit;

namespace photo.Tests.Fixtures;

internal static class TestWorks
{
    public static async Task<WorkResponse> ShareWorkAsync(this HttpClient client, string? shootingContext = null)
    {
        var response = await client.PostAsync("/works", TestImages.Form(TestImages.JpegWithExif(), shootingContext: shootingContext));
        Assert.True(response.IsSuccessStatusCode, $"Share failed [{response.StatusCode}]: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<WorkResponse>())!;
    }

    public static async Task<WorkResponse> AddVersionAsync(this HttpClient client, Guid workId, string? versionNote = null)
    {
        var response = await client.PostAsync($"/works/{workId}/versions", TestImages.VersionForm(TestImages.JpegWithExif(), versionNote));
        Assert.True(response.IsSuccessStatusCode, $"Add Version failed [{response.StatusCode}]: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<WorkResponse>())!;
    }
}
