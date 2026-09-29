namespace Photo.Desktop.Community;

/// <summary>
/// Reads back the hosted status of the Member's Works (ADR-0009 as amended) and reconciles the Community Collection
/// and Community Tags with it. Read-only towards Community; locally it only touches share records and Community Tags.
/// </summary>
public sealed class CommunitySync(CommunityClient client, Func<IReadOnlyList<HostedWork>, DateTimeOffset, SyncOutcome> apply)
{
    /// <summary>The outcome, or null when Community could not be reached (the local state is left as it was).</summary>
    public async Task<SyncOutcome?> RunAsync(CancellationToken ct)
    {
        // Taken before the request, so a Share that goes Live meanwhile is not mistaken for a hosted deletion.
        var readAt = Time.Now();
        IReadOnlyList<HostedWork> works;
        try { works = await client.StatusAsync(ct); }
        catch (Exception e) when (e is HttpRequestException or NotSignedInException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            Log.Info($"Community status not read: {e.Message}");
            return null;
        }
        return apply(works, readAt);
    }
}

/// <summary>The Series requests the maker works through (the library catalog in the app, a fake in tests).</summary>
public interface ISeriesRecords
{
    IReadOnlyList<SeriesRequest> Pending();
    void Created(long requestId, Guid seriesId);
    void Problem(long requestId, string error);
    void Complete(long requestId);
}

/// <summary>What happened to a Series request, for the Member to be told.</summary>
public abstract record SeriesNotice(string Name)
{
    public sealed record Made(string Name, int Works) : SeriesNotice(Name);
    public sealed record NotMade(string Name, string Reason) : SeriesNotice(Name);
}

/// <summary>
/// Turns "Share collection as Series…" requests into Series once all their files are Live: Exhibits each Work, creates
/// the Series (once: its id is remembered) and sets its Works in the collection's order. A one-off: the request is
/// forgotten once the Series exists.
/// </summary>
public sealed class SeriesMaker(ISeriesRecords records, CommunityClient client)
{
    public async Task<IReadOnlyList<SeriesNotice>> RunAsync(IReadOnlyDictionary<FileId, CommunityShare> shares, CancellationToken ct)
    {
        var notices = new List<SeriesNotice>();
        foreach (var request in records.Pending())
        {
            switch (CommunitySeries.Readiness(request, shares))
            {
                case SeriesReadiness.Blocked blocked when request.Error is null:
                    // Stays pending: retrying the failed Shares (or removing them) lets it go ahead.
                    var reason = $"{blocked.FailedFiles} image(s) could not be shared.";
                    records.Problem(request.Id, reason);
                    notices.Add(new SeriesNotice.NotMade(request.Name, reason));
                    break;
                case SeriesReadiness.Ready { WorkIds.Count: 0 }:
                    records.Complete(request.Id);
                    notices.Add(new SeriesNotice.NotMade(request.Name, "None of its images are in Community any more."));
                    break;
                case SeriesReadiness.Ready ready:
                    if (await MakeAsync(request, ready.WorkIds, ct) is not { } notice) return notices; // unreachable: later
                    notices.Add(notice);
                    break;
            }
        }
        return notices;
    }

    /// <summary>The notice once the request is finished either way; null to try again later.</summary>
    async Task<SeriesNotice?> MakeAsync(SeriesRequest request, IReadOnlyList<Guid> workIds, CancellationToken ct)
    {
        foreach (var work in workIds)
        {
            if (Finished(request, await client.ExhibitAsync(work, ct)) is var exhibit and not StepResult.Done) return Notice(request, exhibit);
        }

        var seriesId = request.SeriesId;
        if (seriesId is null)
        {
            var (created, id) = await client.CreateSeriesAsync(request.Name, ct);
            if (Finished(request, created) is not StepResult.Done) return Notice(request, created);
            records.Created(request.Id, id!.Value);
            seriesId = id;
        }

        var filled = await client.SetSeriesWorksAsync(seriesId.Value, workIds, ct);
        if (Finished(request, filled) is not StepResult.Done) return Notice(request, filled);
        records.Complete(request.Id);
        return new SeriesNotice.Made(request.Name, workIds.Count);
    }

    /// <summary>A refusal ends the request; being unreachable leaves it for later.</summary>
    StepResult? Finished(SeriesRequest request, StepResult result)
    {
        if (result is StepResult.Refused) records.Complete(request.Id);
        return result;
    }

    static SeriesNotice? Notice(SeriesRequest request, StepResult? result) =>
        result is StepResult.Refused r ? new SeriesNotice.NotMade(request.Name, r.Reason) : null;
}
