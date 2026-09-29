using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Photo.Desktop.Community;

/// <summary>How one call to Community went, for steps that run after an upload (Exhibit, Post, Series).</summary>
public abstract record StepResult
{
    public sealed record Done : StepResult;

    /// <summary>Community said no for good (a limit, a Group that no longer takes Posts); trying again will not help.</summary>
    public sealed record Refused(string Reason) : StepResult;

    /// <summary>Offline, signed out, or server trouble: worth trying again later.</summary>
    public sealed record Unreachable(string Reason) : StepResult;
}

/// <summary>One of the Member's Works, as the Share dialog offers it for "Add as a Version of…".</summary>
public sealed record WorkSummary(Guid Id, string? ShootingContext, DateTime CreatedAt, int Versions, bool Exhibited);

/// <summary>A Group the Member belongs to, as the Share dialog offers it for Posting.</summary>
public sealed record GroupSummary(Guid Id, string Name);

/// <summary>
/// Community calls other than the upload itself: what the Share dialog needs, the steps after an upload (Exhibit,
/// Post, Series), and reading back the hosted status of the Member's Works (ADR-0009). Images never cross here.
/// </summary>
public sealed class CommunityClient(CommunitySession session)
{
    public async Task<IReadOnlyList<WorkSummary>> MyWorksAsync(CancellationToken ct)
    {
        var works = await GetJsonAsync("/works/mine", ct);
        return works.EnumerateArray().Select(w => new WorkSummary(
            w.GetProperty("id").GetGuid(),
            w.TryGetProperty("shootingContext", out var sc) && sc.ValueKind == JsonValueKind.String ? sc.GetString() : null,
            w.GetProperty("createdAt").GetDateTime(),
            w.GetProperty("versions").GetArrayLength(),
            w.GetProperty("exhibited").GetBoolean())).ToList();
    }

    public async Task<IReadOnlyList<GroupSummary>> MyGroupsAsync(CancellationToken ct)
    {
        var groups = await GetJsonAsync("/members/me/groups", ct);
        return groups.EnumerateArray()
            .Select(g => new GroupSummary(g.GetProperty("id").GetGuid(), g.GetProperty("name").GetString() ?? ""))
            .ToList();
    }

    /// <summary>The hosted status of every Work the Member owns.</summary>
    public async Task<IReadOnlyList<HostedWork>> StatusAsync(CancellationToken ct)
    {
        var works = await GetJsonAsync("/works/mine/community-status", ct);
        return works.EnumerateArray().Select(w => new HostedWork(
            w.GetProperty("workId").GetGuid(),
            w.GetProperty("exhibited").GetBoolean(),
            w.GetProperty("versions").EnumerateArray().Select(v => new HostedVersion(
                v.GetProperty("versionId").GetGuid(),
                v.GetProperty("posts").GetInt32(),
                v.GetProperty("critiques").GetInt32(),
                v.GetProperty("groups").EnumerateArray()
                    .Select(g => new HostedGroup(g.GetProperty("groupId").GetGuid(), g.GetProperty("groupName").GetString() ?? ""))
                    .ToList())).ToList())).ToList();
    }

    /// <summary>Exhibits the Work (already Exhibited counts as done). Over the Free Tier limit is refused.</summary>
    public Task<StepResult> ExhibitAsync(Guid workId, CancellationToken ct) =>
        StepAsync(() => new HttpRequestMessage(HttpMethod.Put, session.ApiUrl($"/works/{workId}/exhibited")), ct);

    /// <summary>Posts the Version to the Group. A Post of it already there counts as done (a retried step).</summary>
    public Task<StepResult> PostAsync(GroupPost post, Guid workId, Guid versionId, CancellationToken ct) =>
        StepAsync(() => new HttpRequestMessage(HttpMethod.Post, session.ApiUrl($"/groups/{post.GroupId}/posts"))
        {
            Content = JsonContent.Create(new { workId, versionId, ownerApproved = post.OwnerApproved, critiqueRequested = post.CritiqueRequested }),
        }, ct, alsoDone: HttpStatusCode.Conflict);

    /// <summary>Creates an empty Series (Paid Tier); its id when Done.</summary>
    public async Task<(StepResult Result, Guid? SeriesId)> CreateSeriesAsync(string name, CancellationToken ct)
    {
        Guid? id = null;
        var result = await StepAsync(() => new HttpRequestMessage(HttpMethod.Post, session.ApiUrl("/members/me/series"))
        {
            Content = JsonContent.Create(new { name }),
        }, ct, read: async response => id = (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid());
        return (result, id);
    }

    /// <summary>Sets the Series to exactly these Works, in this order.</summary>
    public Task<StepResult> SetSeriesWorksAsync(Guid seriesId, IReadOnlyList<Guid> workIds, CancellationToken ct) =>
        StepAsync(() => new HttpRequestMessage(HttpMethod.Put, session.ApiUrl($"/series/{seriesId}/works"))
        {
            Content = JsonContent.Create(new { workIds }),
        }, ct);

    async Task<JsonElement> GetJsonAsync(string path, CancellationToken ct)
    {
        using var response = await session.SendAsync(() => new HttpRequestMessage(HttpMethod.Get, session.ApiUrl(path)), ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    async Task<StepResult> StepAsync(Func<HttpRequestMessage> build, CancellationToken ct, HttpStatusCode? alsoDone = null,
        Func<HttpResponseMessage, Task>? read = null)
    {
        try
        {
            using var response = await session.SendAsync(build, ct);
            if (response.IsSuccessStatusCode || response.StatusCode == alsoDone)
            {
                if (read is not null && response.IsSuccessStatusCode) await read(response);
                return new StepResult.Done();
            }
            var reason = await ReasonAsync(response, ct);
            return ShareUploader.IsTransient(response.StatusCode) ? new StepResult.Unreachable(reason) : new StepResult.Refused(reason);
        }
        catch (NotSignedInException e) { return new StepResult.Unreachable(e.Message); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new StepResult.Unreachable($"Community is unreachable: {e.Message}");
        }
    }

    /// <summary>Community's message: a JSON string, a <c>{ message }</c> object, or plain text; else the status.</summary>
    internal static async Task<string> ReasonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var body = (await response.Content.ReadAsStringAsync(ct)).Trim();
        if (body.Length == 0) return $"Community answered {(int)response.StatusCode}.";
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind == JsonValueKind.String) return doc.RootElement.GetString()!;
            if (doc.RootElement.TryGetProperty("message", out var m) && m.GetString() is { } message) return message;
            if (doc.RootElement.TryGetProperty("detail", out var d) && d.GetString() is { } detail) return detail;
        }
        catch (JsonException) { }
        return body;
    }
}
