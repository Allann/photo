using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Photo.Desktop.Community;

/// <summary>What removing Shares from Community takes with it, for the Member to confirm first.</summary>
public sealed record RemovalCost(int Images, int Posts, int Critiques, int WorksDeleted)
{
    public static readonly RemovalCost None = new(0, 0, 0, 0);
    public RemovalCost Plus(RemovalCost other) =>
        new(Images + other.Images, Posts + other.Posts, Critiques + other.Critiques, WorksDeleted + other.WorksDeleted);
}

/// <summary>The HTTP half of "Remove from Community": the deletion cost of a hosted Version, and deleting it.</summary>
public sealed class ShareRemover(CommunitySession session)
{
    /// <summary>What deleting the Version would take with it; nothing when Community no longer has it.</summary>
    public async Task<RemovalCost> CostAsync(Guid workId, Guid versionId, CancellationToken ct)
    {
        using var response = await session.SendAsync(() => new HttpRequestMessage(HttpMethod.Get, VersionUrl(workId, versionId, "/deletion-cost")), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return RemovalCost.None with { Images = 1 };
        response.EnsureSuccessStatusCode();
        var cost = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        return new RemovalCost(1, cost.GetProperty("posts").GetInt32(), cost.GetProperty("critiques").GetInt32(),
            cost.GetProperty("deletesWork").GetBoolean() ? 1 : 0);
    }

    /// <summary>Deletes the Version (the Work too, if it was the only one). Already gone counts as done.</summary>
    public async Task DeleteAsync(Guid workId, Guid versionId, CancellationToken ct)
    {
        using var response = await session.SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, VersionUrl(workId, versionId, "")), ct);
        if (response.StatusCode != HttpStatusCode.NotFound) response.EnsureSuccessStatusCode();
    }

    string VersionUrl(Guid workId, Guid versionId, string suffix) => session.ApiUrl($"/works/{workId}/versions/{versionId}{suffix}");
}

/// <summary>
/// Removes Shares (ADR-0009, "Remove from Community"): deletes each hosted Version, then forgets the share record so
/// the file leaves the Community Collection. Shares that never reached Community are only forgotten. Local files,
/// tags and edits are never touched.
/// </summary>
public sealed class ShareRemoval(IShareRecords records, ShareRemover remover)
{
    /// <summary>Shares still uploading are left alone: their outcome is not known yet.</summary>
    public static IReadOnlyList<CommunityShare> Removable(IEnumerable<CommunityShare> shares) =>
        shares.Where(s => s.Status != ShareStatus.Uploading).ToList();

    public async Task<RemovalCost> CostAsync(IReadOnlyCollection<CommunityShare> shares, CancellationToken ct)
    {
        var total = RemovalCost.None;
        foreach (var share in shares)
            total = total.Plus(Hosted(share) is var (work, version) ? await remover.CostAsync(work, version, ct) : RemovalCost.None with { Images = 1 });
        return total;
    }

    /// <summary>Removes each Share; returns how many were removed. Stops at the first Community failure.</summary>
    public async Task<int> RemoveAsync(IReadOnlyCollection<CommunityShare> shares, CancellationToken ct)
    {
        var removed = 0;
        foreach (var share in shares)
        {
            if (Hosted(share) is var (work, version)) await remover.DeleteAsync(work, version, ct);
            records.Remove(share.FileId);
            removed++;
        }
        return removed;
    }

    static (Guid Work, Guid Version)? Hosted(CommunityShare share) =>
        share is { WorkId: { } work, VersionId: { } version } ? (work, version) : null;
}
