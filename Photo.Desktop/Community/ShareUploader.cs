using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Photo.Desktop.Community;

/// <summary>What Community made of one upload.</summary>
public abstract record UploadResult
{
    public sealed record Live(Guid WorkId, Guid VersionId) : UploadResult;
    /// <summary><paramref name="Retry"/>: worth sending again later (offline, signed out, server trouble).</summary>
    public sealed record Failed(string Reason, bool Retry) : UploadResult;
}

/// <summary>
/// The HTTP half of a Share: posts one rendered JPG as a new Work, or as the next Version of the Work the Member chose,
/// with its share key, so a retry returns what the first attempt created instead of making a second one.
/// </summary>
public sealed class ShareUploader(CommunitySession session)
{
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    public async Task<UploadResult> UploadAsync(byte[] jpg, string fileName, Guid shareKey, ShareTarget target, CancellationToken ct)
    {
        try
        {
            using var response = await session.SendAsync(() => Request(jpg, fileName, shareKey, target), ct);
            return await ReadAsync(response, target, ct);
        }
        catch (NotSignedInException e)
        {
            return new UploadResult.Failed(e.Message, Retry: true);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new UploadResult.Failed($"Community is unreachable: {e.Message}", Retry: true);
        }
    }

    HttpRequestMessage Request(byte[] jpg, string fileName, Guid shareKey, ShareTarget target)
    {
        var form = new MultipartFormDataContent();
        var photo = new ByteArrayContent(jpg);
        photo.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(photo, "photo", fileName);
        var (path, field, text) = target switch
        {
            ShareTarget.NewWork w => ("/works", "shootingContext", w.ShootingContext),
            ShareTarget.NewVersion v => ($"/works/{v.WorkId}/versions", "versionNote", v.VersionNote),
            _ => throw new ArgumentOutOfRangeException(nameof(target)),
        };
        if (text is not null) form.Add(new StringContent(text), field);
        var request = new HttpRequestMessage(HttpMethod.Post, session.ApiUrl(path)) { Content = form };
        request.Headers.Add(IdempotencyKeyHeader, shareKey.ToString());
        return request;
    }

    static async Task<UploadResult> ReadAsync(HttpResponseMessage response, ShareTarget target, CancellationToken ct)
    {
        if (target is ShareTarget.NewVersion && response.StatusCode == HttpStatusCode.NotFound)
            return new UploadResult.Failed("The Work is no longer in Community.", Retry: false);
        if (!response.IsSuccessStatusCode)
            return new UploadResult.Failed(await CommunityClient.ReasonAsync(response, ct), IsTransient(response.StatusCode));

        var work = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        // A new Version names the Version this key added; a new Work's only Version is its current one.
        var version = work.TryGetProperty("sharedVersionId", out var shared) && shared.ValueKind == JsonValueKind.String
            ? shared.GetGuid()
            : work.GetProperty("currentVersion").GetProperty("id").GetGuid();
        return new UploadResult.Live(work.GetProperty("id").GetGuid(), version);
    }

    /// <summary>Timeouts, throttling, an expired token and server errors pass; anything else Community refused for good.</summary>
    internal static bool IsTransient(HttpStatusCode status) =>
        status is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests or HttpStatusCode.Unauthorized || (int)status >= 500;
}
