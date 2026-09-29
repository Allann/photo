namespace Photo.Desktop.Community;

/// <summary>The share records the worker reads and updates (the library catalog in the app, a fake in tests).</summary>
public interface IShareRecords
{
    CommunityShare? TakeNext();
    void MarkLive(FileId fileId, Guid workId, Guid versionId, string? problem);
    void MarkFailed(FileId fileId, string error, bool retry);
    void Remove(FileId fileId);
}

/// <summary>A file rendered for Share, or why it could not be.</summary>
public sealed record RenderedShare(byte[]? Jpg, string FileName, string? Error)
{
    public static RenderedShare Failed(string error) => new(null, "", error);
}

/// <summary>
/// Uploads queued Shares one at a time while the Member is signed in, then does what the Member asked for with the
/// new Version (Exhibit the Work, Post to Groups), and records each outcome: Live, back in the queue for a transient
/// failure (with backoff), or Failed with Community's reason. Every step is safe to repeat, so a retry redoes them all.
/// </summary>
public sealed class ShareWorker(
    IShareRecords records,
    Func<FileId, Task<RenderedShare>> render,
    ShareUploader uploader,
    CommunityClient client,
    Func<bool> isSignedIn,
    Action changed)
{
    public const int MaxAttempts = 5;

    public enum Outcome { Live, Retry, Failed }

    /// <summary>Works through the queue; returns how long to wait before trying again (zero: nothing to retry).</summary>
    public async Task<TimeSpan> DrainAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && isSignedIn() && TakeNext() is { } share)
        {
            changed();
            var outcome = await ProcessAsync(share, ct);
            changed();
            if (outcome == Outcome.Retry) return Backoff(share.Attempts);
        }
        return TimeSpan.Zero;
    }

    CommunityShare? TakeNext()
    {
        try { return records.TakeNext(); }
        catch (Exception e)
        {
            Log.Error($"Could not read the Share queue: {e.Message}");
            return null;
        }
    }

    public async Task<Outcome> ProcessAsync(CommunityShare share, CancellationToken ct)
    {
        var rendered = await render(share.FileId);
        // Rendering is local: trying again will not help until the file changes.
        if (rendered.Jpg is not { } jpg) return Fail(share, rendered.Error ?? "Could not render a JPG.", retry: false);

        var result = await uploader.UploadAsync(jpg, rendered.FileName, share.ShareKey, share.Target, ct);
        if (result is UploadResult.Failed failed) return Fail(share, failed.Reason, failed.Retry);
        var live = (UploadResult.Live)result;

        var problems = new List<string>();
        foreach (var step in FollowThrough(share, live))
        {
            switch (await step(ct))
            {
                case StepResult.Unreachable u when share.Attempts < MaxAttempts:
                    return Fail(share, u.Reason, retry: true);
                case StepResult.Unreachable u:
                    problems.Add(u.Reason);
                    break;
                case StepResult.Refused r:
                    problems.Add(r.Reason);
                    break;
            }
        }
        try { records.MarkLive(share.FileId, live.WorkId, live.VersionId, problems.Count == 0 ? null : string.Join(" ", problems.Distinct())); }
        catch (Exception e) { Log.Error($"Could not record the Share: {e.Message}"); }
        return Outcome.Live;
    }

    /// <summary>Exhibit first (so a Post of an Exhibited Work shows as such), then each Group's Post.</summary>
    IEnumerable<Func<CancellationToken, Task<StepResult>>> FollowThrough(CommunityShare share, UploadResult.Live live)
    {
        if (share.Exhibit) yield return ct => client.ExhibitAsync(live.WorkId, ct);
        foreach (var post in share.Posts) yield return ct => client.PostAsync(post, live.WorkId, live.VersionId, ct);
    }

    Outcome Fail(CommunityShare share, string error, bool retry)
    {
        retry &= share.Attempts < MaxAttempts;
        try { records.MarkFailed(share.FileId, error, retry); }
        catch (Exception e) { Log.Error($"Could not record the Share failure: {e.Message}"); }
        return retry ? Outcome.Retry : Outcome.Failed;
    }

    /// <summary>10 s, 20 s, 40 s… capped at five minutes.</summary>
    public static TimeSpan Backoff(int attempts) =>
        TimeSpan.FromSeconds(Math.Min(300, 10 * Math.Pow(2, Math.Max(attempts, 1) - 1)));
}
