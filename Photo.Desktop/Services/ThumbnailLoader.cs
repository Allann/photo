using System.Collections.Concurrent;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Models;

namespace Photo.Desktop.Services;

/// <summary>
/// Loads gallery thumbnails off the UI thread. Visible items are requested in priority order; a
/// thumbnail that still needs generating is retried when the backend emits "thumbnail_ready".
/// Decoded bitmaps are kept in a bounded LRU cache keyed by file id.
/// </summary>
public sealed class ThumbnailLoader
{
    public static ThumbnailLoader Instance { get; } = new();

    const int BatchSize = 24;
    const int CacheCapacity = 1500;

    readonly object _lock = new();
    readonly LinkedList<FileItem> _queue = new();
    readonly Dictionary<FileId, LinkedListNode<FileItem>> _queued = new();
    /// <summary>Items waiting on background generation, re-requested when their thumbnail is ready.</summary>
    readonly ConcurrentDictionary<FileId, FileItem> _awaitingGeneration = new();
    readonly Dictionary<FileId, LinkedListNode<(FileId Id, Bitmap Bitmap)>> _cacheIndex = new();
    readonly LinkedList<(FileId Id, Bitmap Bitmap)> _cacheOrder = new();
    readonly SemaphoreSlim _signal = new(0);
    string _cacheKey = "";

    ThumbnailLoader()
    {
        for (int i = 0; i < 2; i++) _ = Task.Run(WorkerLoop);
        AppEvents.On("thumbnail_ready", OnThumbnailReady);
    }

    static int ThumbnailSize => UiSettings.Instance.Settings.ThumbnailSize is 256 or 1024 ? UiSettings.Instance.Settings.ThumbnailSize : 512;
    static bool PreferEmbeddedRaw => UiSettings.Instance.Settings.RawThumbnailSource == "embedded";

    /// <summary>Drop cached bitmaps when the library or thumbnail quality changes.</summary>
    void EnsureCacheKey()
    {
        var key = $"{LibrarySession.Current.LibraryId}:{ThumbnailSize}:{PreferEmbeddedRaw}";
        if (key == _cacheKey) return;
        _cacheKey = key;
        _cacheIndex.Clear();
        _cacheOrder.Clear();
    }

    public Bitmap? TryGetCached(FileId fileId)
    {
        lock (_lock)
        {
            EnsureCacheKey();
            if (!_cacheIndex.TryGetValue(fileId, out var node)) return null;
            _cacheOrder.Remove(node);
            _cacheOrder.AddFirst(node);
            return node.Value.Bitmap;
        }
    }

    void Remember(FileId fileId, Bitmap bitmap)
    {
        lock (_lock)
        {
            if (_cacheIndex.TryGetValue(fileId, out var existing)) _cacheOrder.Remove(existing);
            var node = _cacheOrder.AddFirst((fileId, bitmap));
            _cacheIndex[fileId] = node;
            while (_cacheOrder.Count > CacheCapacity)
            {
                var last = _cacheOrder.Last!;
                _cacheOrder.RemoveLast();
                _cacheIndex.Remove(last.Value.Id);
            }
        }
    }

    public void Invalidate(FileId fileId)
    {
        lock (_lock)
        {
            if (_cacheIndex.Remove(fileId, out var node)) _cacheOrder.Remove(node);
        }
    }

    /// <summary>Forget queued work (the viewport moved); in-flight batches still complete.</summary>
    public void ClearQueue()
    {
        lock (_lock)
        {
            foreach (var item in _queue)
                if (item.ThumbState == ThumbState.Loading) item.ThumbState = ThumbState.None;
            _queue.Clear();
            _queued.Clear();
        }
    }

    /// <summary>Queue thumbnails for items that do not have one yet (earlier items load first).</summary>
    public void Request(IEnumerable<FileItem> items, bool force = false)
    {
        bool added = false;
        lock (_lock)
        {
            EnsureCacheKey();
            foreach (var item in items)
            {
                if (!force)
                {
                    if (item.Thumbnail is not null || item.ThumbState == ThumbState.Failed) continue;
                    if (_cacheIndex.TryGetValue(item.Id, out var cached))
                    {
                        item.Thumbnail = cached.Value.Bitmap;
                        item.ThumbState = ThumbState.Loaded;
                        continue;
                    }
                }
                else
                {
                    Invalidate(item.Id);
                }
                if (_queued.TryGetValue(item.Id, out var existing))
                {
                    _queue.Remove(existing);
                    _queued.Remove(item.Id);
                }
                item.ThumbState = ThumbState.Loading;
                _queued[item.Id] = _queue.AddLast(item);
                if (force) _forced.Add(item.Id);
                added = true;
            }
        }
        if (added) _signal.Release();
    }

    readonly HashSet<FileId> _forced = [];

    void OnThumbnailReady(object? payload)
    {
        if (payload is not Dictionary<string, object?> dict || dict.GetValueOrDefault("file_ids") is not IEnumerable<FileId> ids) return;
        bool invalidate = dict.GetValueOrDefault("invalidate") is true;
        var ready = new List<FileItem>();
        foreach (var id in ids)
        {
            if (invalidate) Invalidate(id);
            if (_awaitingGeneration.TryRemove(id, out var item)) ready.Add(item);
        }
        if (ready.Count > 0) Request(ready);
        if (invalidate) ThumbnailsInvalidated?.Invoke(ids.ToList());
    }

    /// <summary>Raised on the UI thread when the backend replaced existing thumbnails.</summary>
    public event Action<IReadOnlyList<FileId>>? ThumbnailsInvalidated;

    async Task WorkerLoop()
    {
        while (true)
        {
            await _signal.WaitAsync();
            while (true)
            {
                List<FileItem> batch = [];
                HashSet<FileId> forced = [];
                lock (_lock)
                {
                    while (batch.Count < BatchSize && _queue.First is { } first)
                    {
                        _queue.RemoveFirst();
                        _queued.Remove(first.Value.Id);
                        batch.Add(first.Value);
                        if (_forced.Remove(first.Value.Id)) forced.Add(first.Value.Id);
                    }
                }
                if (batch.Count == 0) break;
                try { await LoadBatch(batch, forced); }
                catch (Exception e) { Log.Error($"Thumbnail batch failed: {e.Message}"); }
            }
        }
    }

    async Task LoadBatch(List<FileItem> batch, HashSet<FileId> forced)
    {
        int size = ThumbnailSize;
        bool embedded = PreferEmbeddedRaw;
        var results = new (FileItem Item, Bitmap? Bitmap, bool Failed, bool Pending)[batch.Count];

        await Task.Run(() =>
        {
            var normal = batch.Where(i => !forced.Contains(i.Id)).ToList();
            var forcedItems = batch.Where(i => forced.Contains(i.Id)).ToList();
            var thumbs = new Dictionary<FileId, AThumb?>();
            foreach (var (list, force) in new[] { (normal, false), (forcedItems, true) })
            {
                if (list.Count == 0) continue;
                var requests = list.Select(i => new ThumbRequest
                {
                    FileId = i.Id,
                    FilePath = i.FilePath,
                    FileType = i.File.FileType,
                    Orientation = (int)(i.File.EOrientation ?? 1),
                    AlbumId = i.File.AlbumId,
                }).ToList();
                List<AThumb?> fetched;
                try { fetched = Thumbnails.GetMany(requests, size, embedded, force, false); }
                catch (Exception e)
                {
                    // One unreadable file fails the whole batch: retry per file so the rest still load.
                    Log.Error($"Failed to fetch thumbnails: {e.Message}");
                    fetched = requests.Select(r =>
                    {
                        try { return Thumbnails.Get(r.FileId, r.FilePath ?? "", r.FileType ?? 0, r.Orientation ?? 1, size, embedded, force); }
                        catch { return null; }
                    }).ToList();
                }
                for (int i = 0; i < list.Count; i++) thumbs[list[i].Id] = i < fetched.Count ? fetched[i] : null;
            }

            for (int i = 0; i < batch.Count; i++)
            {
                var item = batch[i];
                var thumb = thumbs.GetValueOrDefault(item.Id);
                if (thumb is null)
                {
                    results[i] = (item, null, false, true);
                    continue;
                }
                if (thumb.ErrorCode != 0 || thumb.ThumbData is not { Length: > 0 } data)
                {
                    results[i] = (item, null, true, false);
                    continue;
                }
                try
                {
                    using var ms = new MemoryStream(data);
                    results[i] = (item, new Bitmap(ms), false, false);
                }
                catch
                {
                    results[i] = (item, null, true, false);
                }
            }
        });

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            foreach (var (item, bitmap, failed, pending) in results)
            {
                if (bitmap is not null)
                {
                    Remember(item.Id, bitmap);
                    item.Thumbnail = bitmap;
                    item.ThumbState = ThumbState.Loaded;
                }
                else if (failed)
                {
                    item.ThumbState = ThumbState.Failed;
                }
                else if (pending)
                {
                    // Generation was scheduled in the background; wait for thumbnail_ready.
                    _awaitingGeneration[item.Id] = item;
                }
            }
        });
    }

    /// <summary>Load a single thumbnail (album covers, dialogs) without touching the gallery queue.</summary>
    public async Task<Bitmap?> LoadAsync(FileId fileId)
    {
        if (TryGetCached(fileId) is { } cached) return cached;
        int size = ThumbnailSize;
        bool embedded = PreferEmbeddedRaw;
        var bitmap = await Task.Run(() =>
        {
            try
            {
                var thumb = Thumbnails.GetById(fileId, size, embedded, false);
                if (thumb is null || thumb.ErrorCode != 0 || thumb.ThumbData is not { Length: > 0 } data) return null;
                using var ms = new MemoryStream(data);
                return new Bitmap(ms);
            }
            catch { return null; }
        });
        if (bitmap is not null) Remember(fileId, bitmap);
        return bitmap;
    }
}
