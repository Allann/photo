using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Photo.Desktop.Infrastructure;

namespace Photo.Desktop.Services;

public enum AlbumScanState { Complete, Scanning, Queued, Paused }

/// <summary>
/// The album scan queue (libConfig.index + processNextAlbum). The head of the queue is scanned by
/// the backend; progress arrives through index_progress / index_finished events.
/// Status: 0 idle, 1 indexing, 2 paused.
/// </summary>
public sealed partial class IndexingService : ObservableObject
{
    public static IndexingService Instance { get; } = new();

    IndexState State => LibrarySession.Current.State.Index;

    [ObservableProperty] public partial string Phase { get; set; } = "discovering";
    [ObservableProperty] public partial long Discovered { get; set; }
    [ObservableProperty] public partial long Processed { get; set; }
    [ObservableProperty] public partial long SearchReady { get; set; }
    [ObservableProperty] public partial long Total { get; set; }
    [ObservableProperty] public partial long SearchTotal { get; set; }
    [ObservableProperty] public partial long Failed { get; set; }
    [ObservableProperty] public partial long CurrentSize { get; set; }
    /// <summary>Bumped on every queue/status change so views can re-read derived state.</summary>
    [ObservableProperty] public partial int Revision { get; set; }

    /// <summary>A crash trace matched the queue head; the UI asks whether to continue or skip the file.</summary>
    public event Action<string>? RecoveryRequested;
    /// <summary>An album finished scanning (album id).</summary>
    public event Action<AlbumId>? AlbumFinished;

    bool _recoveryInProgress;

    IndexingService()
    {
        AppEvents.On<IndexProgressPayload>("index_progress", OnProgress);
        AppEvents.On<IndexFinishedPayload>("index_finished", OnFinished);
    }

    public int Status => State.Status;
    public AlbumId? ActiveAlbumId => State.AlbumQueue.Count > 0 ? State.AlbumQueue[0] : null;
    public bool IsAnyIndexing => State.AlbumQueue.Count > 0 && State.Status != 2;
    public string AlbumName => State.AlbumName;

    public int QueueIndex(AlbumId albumId) => State.AlbumQueue.IndexOf(albumId);
    public bool IsPaused(AlbumId albumId) => State.PausedAlbumIds.Contains(albumId);

    public AlbumScanState GetState(AlbumId albumId)
    {
        int index = QueueIndex(albumId);
        if (State.Status == 2 && index >= 0) return AlbumScanState.Paused;
        if (index == 0) return AlbumScanState.Scanning;
        if (index > 0) return AlbumScanState.Queued;
        if (IsPaused(albumId)) return AlbumScanState.Paused;
        return AlbumScanState.Complete;
    }

    void Changed()
    {
        LibrarySession.Current.Save();
        Revision++;
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(IsAnyIndexing));
        OnPropertyChanged(nameof(ActiveAlbumId));
        OnPropertyChanged(nameof(AlbumName));
    }

    void SyncStatus()
    {
        State.Status = State.AlbumQueue.Count > 0 ? 1 : State.PausedAlbumIds.Count > 0 ? 2 : 0;
    }

    void ResetProgress()
    {
        Phase = "discovering";
        Discovered = Processed = SearchReady = Total = SearchTotal = Failed = CurrentSize = 0;
    }

    /// <summary>Resume a queue that was left running (called once the main window is up).</summary>
    public void ResumeIfNeeded()
    {
        if (State.AlbumQueue.Count > 0 && State.Status == 1) _ = ProcessNext();
    }

    /// <summary>Queue an album (clickIndexAlbum) and start scanning.</summary>
    public void Enqueue(AlbumId albumId)
    {
        State.PausedAlbumIds.Remove(albumId);
        if (QueueIndex(albumId) == -1) State.AlbumQueue.Add(albumId);
        bool wasRunning = State.Status == 1 && State.AlbumQueue.Count > 1;
        State.Status = 1;
        Changed();
        if (!wasRunning && !_recoveryInProgress) _ = ProcessNext();
    }

    /// <summary>Stop scanning an album and remember it as paused (clickCancelIndexAlbum).</summary>
    public void Cancel(AlbumId albumId)
    {
        int index = QueueIndex(albumId);
        if (index == -1) return;
        State.AlbumQueue.RemoveAt(index);
        if (!IsPaused(albumId)) State.PausedAlbumIds.Add(albumId);
        if (index == 0)
        {
            LibraryOperations.CancelIndexing(albumId);
            SyncStatus();
            Changed();
            if (State.AlbumQueue.Count > 0)
                DispatcherTimer.RunOnce(() => _ = ProcessNext(), TimeSpan.FromSeconds(1));
        }
        else
        {
            SyncStatus();
            Changed();
        }
    }

    /// <summary>Forget an album entirely (it was removed from the library).</summary>
    public void Forget(AlbumId albumId)
    {
        State.AlbumQueue.Remove(albumId);
        State.PausedAlbumIds.Remove(albumId);
        if (State.AlbumQueue.Count == 0 && State.PausedAlbumIds.Count == 0)
        {
            State.AlbumName = "";
            ResetProgress();
        }
        SyncStatus();
        Changed();
    }

    /// <summary>Start the scan at the head of the queue (processNextAlbum).</summary>
    public async Task ProcessNext(string? skipFilePath = null, bool skipRecoveryCheck = false)
    {
        if (State.AlbumQueue.Count == 0)
        {
            if (State.Status != 2) State.Status = 0;
            Changed();
            return;
        }
        AlbumId albumId = State.AlbumQueue[0];
        Phase = "complete";
        Album? album = null;
        try { album = await Task.Run(() => LibraryOperations.GetAlbum(albumId)); }
        catch { }
        if (album is null)
        {
            State.AlbumQueue.RemoveAt(0);
            await ProcessNext();
            return;
        }
        if (skipFilePath is null && !skipRecoveryCheck)
        {
            var recovery = await Task.Run(Utils.ReadIndexTrace);
            if (recovery is not null && recovery.AlbumId == albumId.Value)
            {
                State.Status = 2;
                Changed();
                RecoveryRequested?.Invoke(recovery.FilePath ?? "");
                return;
            }
        }
        State.Status = 1;
        State.PausedAlbumIds.Remove(albumId);
        State.AlbumName = album.Name;
        ResetProgress();
        Changed();
        var settings = UiSettings.Instance.Settings;
        LibraryOperations.IndexAlbum(albumId, settings.ThumbnailSize, settings.RawThumbnailSource == "embedded", skipFilePath,
            settings.GroupRawJpegPairs);
    }

    /// <summary>Continue after a crash-recovery prompt, optionally skipping the file that crashed.</summary>
    public async Task ContinueAfterRecovery(string? skipFilePath)
    {
        await Task.Run(Utils.ClearIndexTrace);
        _recoveryInProgress = true;
        try { await ProcessNext(skipFilePath, true); }
        finally { _recoveryInProgress = false; }
    }

    public void CancelRecovery()
    {
        State.Status = 2;
        Changed();
    }

    /// <summary>Pause every running scan (library switch); the queue is kept for later.</summary>
    public void CancelAllForSwitch()
    {
        foreach (var albumId in State.AlbumQueue.ToList()) LibraryOperations.CancelIndexing(albumId);
    }

    /// <summary>The per-library state was reloaded (library switch).</summary>
    public void Reload()
    {
        ResetProgress();
        Changed();
    }

    void OnProgress(IndexProgressPayload p)
    {
        if (ActiveAlbumId != p.AlbumId) return;
        Phase = string.IsNullOrEmpty(p.Phase) ? Phase : p.Phase;
        Discovered = p.Discovered;
        Processed = p.Processed > 0 ? p.Processed : p.Current;
        SearchReady = p.SearchReady;
        Total = p.Total;
        SearchTotal = p.SearchTotal;
        Failed = p.Failed;
        CurrentSize = p.CurrentSize;
        State.Indexed = Processed;
        State.Total = Total;
    }

    void OnFinished(IndexFinishedPayload p)
    {
        if (ActiveAlbumId == p.AlbumId)
        {
            Phase = string.IsNullOrEmpty(p.Phase) ? "complete" : p.Phase;
            Discovered = p.Total;
            Processed = p.Processed > 0 ? p.Processed : p.Indexed;
            SearchReady = p.SearchReady;
            Total = p.Total;
            SearchTotal = p.SearchTotal;
            Failed = p.Failed;
            State.AlbumQueue.RemoveAt(0);
            if (State.AlbumQueue.Count > 0) _ = ProcessNext();
            else
            {
                SyncStatus();
                Changed();
            }
        }
        AlbumFinished?.Invoke(p.AlbumId);
        AppEvents.Publish("album-cover-changed", new AlbumCoverChanged(p.AlbumId, null));
    }

    // ---------------------------------------------------------------------------------
    // Status bar / progress text (Content.vue statusBarScanText, topProgressPercent)
    // ---------------------------------------------------------------------------------

    public string ProgressText()
    {
        var loc = Loc.Instance;
        string n(long v) => Fmt.Number(v);
        return Phase switch
        {
            "preparing_previews" => loc.T("search.index.preparing_previews", ("count", n(Processed)), ("total", n(Total))),
            "preparing_search" => loc.T("search.index.preparing_search", ("count", n(SearchReady)), ("total", n(SearchTotal))),
            "complete" => Failed > 0 ? loc.T("search.index.complete_with_issues", ("count", n(Failed))) : loc.Get("search.index.complete"),
            _ => loc.T("search.index.discovering", ("count", n(Discovered)), ("total", n(Total))),
        };
    }

    public double ProgressPercent()
    {
        static double Ratio(long current, long max) => max > 0 ? Math.Clamp((double)current / max, 0, 1) : 0;
        return Phase switch
        {
            "preparing_previews" => 46 + Math.Round(Ratio(Processed, Total) * 44),
            "preparing_search" => 91 + Math.Round(Ratio(SearchReady, SearchTotal) * 8),
            _ => Math.Max(1, Math.Round(Ratio(Discovered, Total) * 45)),
        };
    }

    public bool ShowTopProgress => State.Status == 1 && State.AlbumQueue.Count > 0 && Phase != "complete";
}

/// <summary>Payload of the UI "album-cover-changed" event; a null file id means "reload from the catalog".</summary>
public sealed record AlbumCoverChanged(AlbumId AlbumId, FileId? FileId);
