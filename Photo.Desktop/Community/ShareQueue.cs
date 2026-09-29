using Avalonia.Threading;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.Community;

/// <summary>
/// The app's Share queue: queues files, keeps their statuses for the UI, and runs a <see cref="ShareWorker"/> in the
/// background against the open library whenever the Member is signed in. After Shares go Live (and every few
/// minutes) it reads back their hosted status, and it makes Series requested from collections once they are ready.
/// </summary>
public static class ShareQueue
{
    /// <summary>Published after any share record changes (payload: nothing).</summary>
    public const string ChangedEvent = "community-shares-changed";

    static readonly TimeSpan SyncInterval = TimeSpan.FromMinutes(5);
    static readonly SemaphoreSlim Wake = new(0);
    static CancellationTokenSource? _run;
    static volatile bool _syncWanted = true;
    static DateTimeOffset _lastSync = DateTimeOffset.MinValue;

    static readonly CommunityClient Client = new(CommunitySession.Instance);

    static readonly ShareWorker Worker = new(
        new LibraryShareRecords(),
        fileId => ShareFiles.RenderAsync(fileId, AFile.GetFileInfo),
        new ShareUploader(CommunitySession.Instance),
        Client,
        () => CommunitySession.Instance.IsSignedIn,
        () => Reload(requeueInterrupted: false));

    static readonly CommunitySync Sync = new(Client, CommunityShares.ApplyHostedStatus);
    static readonly SeriesMaker Series = new(new LibrarySeriesRecords(), Client);

    /// <summary>Latest status per file, for thumbnails and the Community Collection.</summary>
    public static IReadOnlyDictionary<FileId, CommunityShare> Statuses { get; private set; } = new Dictionary<FileId, CommunityShare>();

    public static void Start()
    {
        if (_run is not null) return;
        _run = new CancellationTokenSource();
        CommunitySession.Instance.SignedInChanged += () => { _syncWanted = true; Nudge(); };
        AppEvents.On("library-switched", _ => { Reload(requeueInterrupted: true); _syncWanted = true; Nudge(); });
        Reload(requeueInterrupted: true);
        _ = Task.Run(() => RunAsync(_run.Token));
    }

    public static void Stop() => _run?.Cancel();

    /// <summary>Reads back Community's status now (the "Refresh from Community" menu item).</summary>
    public static void SyncSoon()
    {
        _syncWanted = true;
        Nudge();
    }

    /// <summary>Queues each file as the Member chose in the Share dialog; returns how many were queued.</summary>
    public static async Task<int> ShareAsync(IReadOnlyCollection<ShareRequest> requests)
    {
        var queued = await Task.Run(() => CommunityShares.Queue(requests));
        Queued();
        return queued.Count;
    }

    /// <summary>Shares the collection's files not yet in Community and records the Series to make from them.</summary>
    public static async Task<int> ShareSeriesAsync(string name, IReadOnlyList<FileId> orderedFileIds)
    {
        var (_, queued) = await Task.Run(() => CommunitySeries.Request(name, orderedFileIds));
        Queued();
        return queued.Count;
    }

    static void Queued()
    {
        Reload(requeueInterrupted: false);
        AppEvents.Publish("collections-changed");
        Nudge();
    }

    /// <summary>Sends every Failed Share again with its original key and choices.</summary>
    public static async Task<int> RetryFailedAsync()
    {
        var count = await Task.Run(CommunityShares.RetryFailed);
        Queued();
        return count;
    }

    /// <summary>The Member has seen the Critiques so far; the "new" counts start again from here.</summary>
    public static async Task MarkCritiquesSeenAsync()
    {
        await Task.Run(CommunityShares.MarkCritiquesSeen);
        Reload(requeueInterrupted: false);
    }

    static readonly ShareRemoval Removal = new(new LibraryShareRecords(), new ShareRemover(CommunitySession.Instance));

    /// <summary>This selection's Shares that can be removed now (anything still uploading is left alone).</summary>
    public static IReadOnlyList<CommunityShare> RemovableShares(IEnumerable<FileId> fileIds) =>
        ShareRemoval.Removable(fileIds.Select(id => Statuses.GetValueOrDefault(id)).OfType<CommunityShare>());

    public static Task<RemovalCost> RemovalCostAsync(IReadOnlyCollection<CommunityShare> shares) =>
        Removal.CostAsync(shares, CancellationToken.None);

    /// <summary>Removes the Shares from Community and the Community Collection; returns how many were removed.</summary>
    public static async Task<int> RemoveAsync(IReadOnlyCollection<CommunityShare> shares)
    {
        try { return await Removal.RemoveAsync(shares, CancellationToken.None); }
        finally
        {
            Reload(requeueInterrupted: false);
            AppEvents.Publish("collections-changed");
            Dispatcher.UIThread.Post(() => AppEvents.Publish("tags-changed"));
        }
    }

    /// <summary>What the Share dialog offers: the Member's Works, their Groups, and their Exhibit limit.</summary>
    public static async Task<ShareOptions> ShareOptionsAsync()
    {
        var session = CommunitySession.Instance;
        await session.RefreshProfileAsync();
        var works = Client.MyWorksAsync(CancellationToken.None);
        var groups = Client.MyGroupsAsync(CancellationToken.None);
        return new ShareOptions(await works, await groups, session.Profile?.ExhibitLimit);
    }

    /// <summary>The local file name Shared as <paramref name="workId"/>, if this library has one.</summary>
    public static string? LocalNameOf(Guid workId) =>
        Statuses.Values.FirstOrDefault(s => s.WorkId == workId) is { } share ? AFile.GetFileInfo(share.FileId)?.Name : null;

    static void Nudge() => Wake.Release();

    static void Reload(bool requeueInterrupted)
    {
        try
        {
            if (requeueInterrupted) CommunityShares.RequeueInterrupted();
            var before = Statuses;
            Statuses = CommunityShares.All().ToDictionary(s => s.FileId);
            // A Share that just went Live is worth reading back soon.
            if (Statuses.Values.Any(s => s.Status == ShareStatus.Live && before.GetValueOrDefault(s.FileId)?.Status != ShareStatus.Live))
                _syncWanted = true;
        }
        catch (Exception e)
        {
            // No library open yet, or an older catalog still migrating.
            Log.Error($"Community shares unavailable: {e.Message}");
            Statuses = new Dictionary<FileId, CommunityShare>();
        }
        Dispatcher.UIThread.Post(() => AppEvents.Publish(ChangedEvent));
    }

    /// <summary>Sleeps until something is queued, the Member signs in, or a backoff ends; then drains, syncs and makes Series.</summary>
    static async Task RunAsync(CancellationToken ct)
    {
        var backoff = TimeSpan.Zero;
        while (!ct.IsCancellationRequested)
        {
            await Wake.WaitAsync(backoff == TimeSpan.Zero ? TimeSpan.FromMinutes(1) : backoff, ct);
            backoff = await Worker.DrainAsync(ct);
            if (!CommunitySession.Instance.IsSignedIn) continue;
            try
            {
                await SyncIfDueAsync(ct);
                await MakeSeriesAsync(ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Log.Error($"Community read-back failed: {e.Message}");
            }
        }
    }

    static async Task SyncIfDueAsync(CancellationToken ct)
    {
        if (!_syncWanted && DateTimeOffset.UtcNow - _lastSync < SyncInterval) return;
        _syncWanted = false;
        if (await Sync.RunAsync(ct) is not { } outcome) return;
        _lastSync = DateTimeOffset.UtcNow;
        Reload(requeueInterrupted: false);
        if (outcome.Removed > 0) AppEvents.Publish("collections-changed");
        Dispatcher.UIThread.Post(() => AppEvents.Publish("tags-changed"));
    }

    static async Task MakeSeriesAsync(CancellationToken ct)
    {
        foreach (var notice in await Series.RunAsync(Statuses, ct))
        {
            var L = Loc.Instance;
            if (notice is SeriesNotice.Made made) Toast.Success(L.T("community.series_made_toast", ("name", made.Name), ("count", made.Works)));
            else if (notice is SeriesNotice.NotMade notMade) Toast.Error(L.T("community.series_not_made_toast", ("name", notMade.Name), ("reason", notMade.Reason)));
        }
    }

    /// <summary>The app's queue behind <see cref="IShareQueue"/>, for <see cref="CommunityActions"/>.</summary>
    public sealed class AppShareQueueAdapter : IShareQueue
    {
        public IReadOnlyDictionary<FileId, CommunityShare> Statuses => ShareQueue.Statuses;
        public string? LocalNameOf(Guid workId) => ShareQueue.LocalNameOf(workId);
        public Task<ShareOptions> ShareOptionsAsync() => ShareQueue.ShareOptionsAsync();
        public Task<int> ShareAsync(IReadOnlyCollection<ShareRequest> requests) => ShareQueue.ShareAsync(requests);
        public Task<int> ShareSeriesAsync(string name, IReadOnlyList<FileId> orderedFileIds) => ShareQueue.ShareSeriesAsync(name, orderedFileIds);
        public IReadOnlyList<CommunityShare> RemovableShares(IEnumerable<FileId> fileIds) => ShareQueue.RemovableShares(fileIds);
        public Task<RemovalCost> RemovalCostAsync(IReadOnlyCollection<CommunityShare> shares) => ShareQueue.RemovalCostAsync(shares);
        public Task<int> RemoveAsync(IReadOnlyCollection<CommunityShare> shares) => ShareQueue.RemoveAsync(shares);
    }

    /// <summary>The open library's share records.</summary>
    sealed class LibraryShareRecords : IShareRecords
    {
        public CommunityShare? TakeNext() => CommunityShares.TakeNext();
        public void MarkLive(FileId fileId, Guid workId, Guid versionId, string? problem) => CommunityShares.MarkLive(fileId, workId, versionId, problem);
        public void MarkFailed(FileId fileId, string error, bool retry) => CommunityShares.MarkFailed(fileId, error, retry);
        public void Remove(FileId fileId) => CommunityShares.Remove(fileId);
    }

    /// <summary>The open library's Series requests.</summary>
    sealed class LibrarySeriesRecords : ISeriesRecords
    {
        public IReadOnlyList<SeriesRequest> Pending() => CommunitySeries.Pending();
        public void Created(long requestId, Guid seriesId) => CommunitySeries.Created(requestId, seriesId);
        public void Problem(long requestId, string error) => CommunitySeries.Problem(requestId, error);
        public void Complete(long requestId) => CommunitySeries.Complete(requestId);
    }
}
