using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Models;
using Photo.Desktop.Services;
using Photo.Desktop.ViewModels;

namespace Photo.Desktop.Views.Panels;

/// <summary>
/// Duplicate and similar photo finder (DedupPane.vue). Exact duplicates come from the content-hash scan
/// (<see cref="Dedup"/>); similar photos from the CLIP-embedding scan (<see cref="Similar"/>).
/// </summary>
public sealed class DedupPane : Border, IDisposable
{
    static Loc L => Loc.Instance;
    static DedupSettings Settings => UiSettings.Instance.Dedup;
    const long LargeSimilarThreshold = 10_000;
    const int SimilarPageSize = 100;
    /// <summary>The scope of the last completed exact scan (shared across pane instances like the original).</summary>
    static string _lastScanKey = "";
    static int _similarViewVersion;

    sealed class Item
    {
        public FileId FileId;
        public bool IsKeep;
        public AFile? File;
    }

    sealed class Group
    {
        public long Id;
        public long FileCount;
        public long FileSize;
        public long TotalSize;
        public List<Item> Items = [];
        public AFile? Representative;
        public bool Detailed;
        public Item? Keep => Items.FirstOrDefault(i => i.IsKeep);
    }

    readonly ContentViewModel _vm;
    readonly StackPanel _tabs = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    readonly IconButton _refresh = new() { Icon = "refresh", Size = IconButtonSize.Small };
    readonly Panel _body = new();
    readonly Dictionary<FileId, Bitmap?> _thumbs = new();
    readonly HashSet<FileId> _thumbLoading = [];
    readonly IDisposable _dedupSub, _similarSub;
    DispatcherTimer? _poll;
    string _scanKey = "";
    string _similarKey = "";
    bool _disposed;

    // Exact duplicates.
    bool _dedupLoading = true, _dedupError, _queued;
    List<Group> _groups = [];
    long _totalGroups, _totalDuplicateFiles, _totalReclaimable;
    long? _selectedGroupId;
    readonly Dictionary<long, HashSet<FileId>> _dupSelected = new();
    readonly Dictionary<AlbumId, string> _albumRoots = new();

    // Similar photos.
    bool _similarLoading, _similarError, _similarScanned, _eligibleLoading;
    SimilarScanStatus _similarStatus = new();
    List<Group> _similarGroups = [];
    long _similarTotal, _similarPhotoCount, _similarPhotoBytes, _eligibleCount;
    long? _selectedSimilarId;
    string _similarLoadedScope = "";
    readonly Dictionary<long, HashSet<FileId>> _similarSelected = new();

    string ActiveTab => Settings.ActiveTab == "similar" ? "similar" : "duplicates";

    public DedupPane(ContentViewModel vm)
    {
        _vm = vm;
        CornerRadius = new CornerRadius(8);
        this.Bind(BackgroundProperty, this.GetResourceObservable("Base200Brush"));
        _refresh.Click += (_, _) =>
        {
            if (ActiveTab == "duplicates") _ = TriggerDedup(force: true);
            else _ = ReanalyzeSimilar();
        };
        var close = new IconButton { Icon = "close", Size = IconButtonSize.Small, Tooltip = L.Get("msgbox.close") };
        close.Click += (_, _) => UiSettings.Instance.RightPanel.Show = false;
        var header = new DockPanel { Margin = new Thickness(8) };
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        right.Children.Add(_refresh);
        right.Children.Add(close);
        DockPanel.SetDock(right, Dock.Right);
        header.Children.Add(right);
        header.Children.Add(_tabs);
        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        _body.Margin = new Thickness(8, 0, 8, 8);
        root.Children.Add(_body);
        Child = root;

        _dedupSub = AppEvents.On<DedupScanStatus>("dedup-scan-progress", s =>
        {
            _totalGroups = Math.Max(s.Groups, _totalGroups);
            if (s.State == "running") EnsurePolling();
            else if (s.State is "finished" or "idle" or "error") _ = OnDedupSettled();
        });
        _similarSub = AppEvents.On<SimilarScanStatus>("similar-scan-progress", s =>
        {
            if (s.ScopeKey != _similarKey) return;
            _similarStatus = s;
            switch (s.State)
            {
                case "running": _similarLoading = true; break;
                case "error":
                    _similarLoading = false;
                    _similarError = true;
                    break;
                case "finished":
                    _similarLoading = false;
                    _similarScanned = true;
                    _ = FetchSimilarGroups();
                    break;
                case "idle": _similarLoading = false; break;
            }
            Render();
        });
        _vm.RowsReset += OnScopeMaybeChanged;
        UiSettings.Instance.Settings.SimilarPhotos.PropertyChanged += OnThresholdChanged;
        _vm.SelectedFileChanged += OnSelectedFileChanged;
        UpdateScope();
        Render();
        Dispatcher.UIThread.Post(() =>
        {
            _ = TriggerDedup();
            if (ActiveTab == "similar") _ = OpenSimilarTab();
        }, DispatcherPriority.Background);
    }

    public void Dispose()
    {
        _disposed = true;
        _poll?.Stop();
        _dedupSub.Dispose();
        _similarSub.Dispose();
        _vm.RowsReset -= OnScopeMaybeChanged;
        _vm.SelectedFileChanged -= OnSelectedFileChanged;
        UiSettings.Instance.Settings.SimilarPhotos.PropertyChanged -= OnThresholdChanged;
        _vm.SetDedupStatuses(new());
    }

    void OnSelectedFileChanged(FileItem? file) => Render();

    void OnThresholdChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => OnScopeMaybeChanged();

    float Threshold
    {
        get
        {
            int index = UiSettings.Instance.Settings.SimilarPhotos.GroupingThresholdIndex;
            return UiSettings.SimilarPhotoGroupingThresholds.ElementAtOrDefault(index) is var t and > 0 ? t : 0.93f;
        }
    }

    bool UpdateScope()
    {
        var (_, _, _, key) = _vm.DedupScope();
        var similarBase = $"{key}|threshold:{Threshold}";
        bool changed = key != _scanKey || !_similarKey.StartsWith(similarBase + "|", StringComparison.Ordinal);
        if (!changed) return false;
        _scanKey = key;
        _similarKey = $"{similarBase}|similar-view:{++_similarViewVersion}";
        return true;
    }

    void OnScopeMaybeChanged()
    {
        var previousKey = _scanKey;
        if (!UpdateScope()) return;
        _selectedGroupId = null;
        ResetSimilar();
        _similarLoading = ActiveTab == "similar";
        if (previousKey != _scanKey) _ = TriggerDedup();
        else if (ActiveTab == "similar") _ = OpenSimilarTab();
        Render();
    }

    // ---------------------------------------------------------------------------------
    // Exact duplicates
    // ---------------------------------------------------------------------------------

    void EnsurePolling()
    {
        if (_poll is not null) return;
        _poll = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, async (_, _) =>
        {
            var status = await Task.Run(Dedup.GetStatus);
            _totalGroups = Math.Max(status.Groups, _groups.Count);
            if (status.State != "running" && !status.IsScanning) await OnDedupSettled();
        });
        _poll.Start();
    }

    void StopPolling()
    {
        _poll?.Stop();
        _poll = null;
    }

    async Task TriggerDedup(bool force = false)
    {
        if (_disposed) return;
        _dedupLoading = true;
        _dedupError = false;
        Render();
        try
        {
            var status = await Task.Run(Dedup.GetStatus);
            if (status.State == "running" || status.IsScanning)
            {
                _queued = true;
                Dedup.Cancel();
                EnsurePolling();
                return;
            }
            if (!force && _lastScanKey == _scanKey)
            {
                await FetchGroups();
                _dedupLoading = false;
                Render();
                if (ActiveTab == "similar") await OpenSimilarTab();
                return;
            }
            var (p, collection, ids, key) = _vm.DedupScope();
            if (p is null && ids is null && collection is null)
            {
                // Smart albums scan their resolved file ids.
                var query = _vm.Query;
                ids = await Task.Run(() => { try { return query.FileIds(); } catch { return []; } });
            }
            await Task.Run(() => Dedup.StartScan(ids is null ? p : null, ids is null ? collection : null, ids));
            _lastScanKey = key;
            var latest = await Task.Run(Dedup.GetStatus);
            if (latest.State == "running") EnsurePolling();
            else await OnDedupSettled();
        }
        catch (Exception e)
        {
            if (e.Message.Contains("already running"))
            {
                _queued = true;
                Dedup.Cancel();
                EnsurePolling();
                return;
            }
            Log.Error($"Dedup scan failed: {e.Message}");
            ShowDedupError();
        }
    }

    async Task OnDedupSettled()
    {
        var status = await Task.Run(Dedup.GetStatus);
        if (status.State == "running" || status.IsScanning)
        {
            EnsurePolling();
            return;
        }
        StopPolling();
        if (_queued)
        {
            _queued = false;
            await TriggerDedup(force: true);
            return;
        }
        if (status.State == "error")
        {
            ShowDedupError();
            return;
        }
        await FetchGroups();
        _dedupLoading = false;
        Render();
        if (ActiveTab == "similar") await OpenSimilarTab();
    }

    void ShowDedupError()
    {
        StopPolling();
        _lastScanKey = "";
        _groups = [];
        PublishStatuses();
        _selectedGroupId = null;
        _totalGroups = _totalDuplicateFiles = _totalReclaimable = 0;
        _dedupError = true;
        _dedupLoading = false;
        Render();
    }

    async Task FetchGroups()
    {
        try
        {
            var (groups, overview) = await Task.Run(() => (Dedup.ListGroups(1, 0, "count_desc", "all"), Dedup.GetOverview()));
            _groups = groups.Select(g =>
            {
                var items = g.Items.Select(i => new Item { FileId = i.FileId, IsKeep = i.IsKeep == 1, File = i.File }).ToList();
                var keep = items.FirstOrDefault(i => i.IsKeep);
                if (keep is not null) items = [keep, .. items.Where(i => i != keep)];
                return new Group { Id = g.Id, FileCount = g.FileCount, FileSize = g.FileSize, TotalSize = g.TotalSize, Items = items, Detailed = true };
            }).ToList();
            _totalGroups = overview.TotalGroups;
            _totalDuplicateFiles = overview.TotalFiles;
            _totalReclaimable = overview.TotalReclaimableBytes;
            var available = _groups.Select(g => g.Id).ToHashSet();
            foreach (var key in _dupSelected.Keys.Where(k => !available.Contains(k)).ToList()) _dupSelected.Remove(key);
            foreach (var g in _groups)
                if (!_dupSelected.ContainsKey(g.Id)) _dupSelected[g.Id] = g.Items.Where(i => !i.IsKeep).Select(i => i.FileId).ToHashSet();
            _selectedGroupId = _selectedGroupId is { } s && available.Contains(s) ? s : _groups.FirstOrDefault()?.Id;
            await HydrateAlbumRoots();
            _dedupError = false;
            PublishStatuses();
        }
        catch (Exception e)
        {
            Log.Error($"Dedup groups failed: {e.Message}");
            ShowDedupError();
        }
    }

    async Task HydrateAlbumRoots()
    {
        var ids = _groups.SelectMany(g => g.Items).Select(i => i.File?.AlbumId).OfType<AlbumId>().Where(id => !_albumRoots.ContainsKey(id)).Distinct().ToList();
        var roots = await Task.Run(() => ids.Select(id =>
        {
            try { return (id, LibraryOperations.GetAlbum(id)?.Path ?? ""); }
            catch { return (id, ""); }
        }).ToList());
        foreach (var (id, path) in roots) _albumRoots[id] = path;
    }

    void PublishStatuses()
    {
        var statuses = new Dictionary<FileId, string>();
        foreach (var g in _groups)
            foreach (var i in g.Items)
                statuses[i.FileId] = i.IsKeep ? "keep" : "dup";
        _vm.SetDedupStatuses(statuses);
    }

    Group? ActiveGroup => _groups.FirstOrDefault(g => g.Id == _selectedGroupId);

    HashSet<FileId> DupSet(long groupId) => _dupSelected.TryGetValue(groupId, out var s) ? s : _dupSelected[groupId] = [];

    async Task SetKeep(Group group, FileId fileId)
    {
        try { await Task.Run(() => Dedup.SetKeep(group.Id, fileId)); }
        catch (Exception e)
        {
            Toast.Error(e.Message);
            return;
        }
        foreach (var item in group.Items) item.IsKeep = item.FileId == fileId;
        var keep = group.Items.First(i => i.IsKeep);
        group.Items = [keep, .. group.Items.Where(i => i != keep)];
        DupSet(group.Id).Remove(fileId);
        PublishStatuses();
        SelectFile(fileId);
        Render();
    }

    async Task DeleteSelectedDuplicates(Group group)
    {
        var set = DupSet(group.Id);
        var files = group.Items.Where(i => set.Contains(i.FileId) && i.File is not null).Select(i => i.File!).ToList();
        long bytes = files.Sum(f => f.Size);
        var deleted = await _vm.DeleteDedupFiles(files, bytes, similar: false);
        ApplyDeleted(group, deleted);
    }

    void ApplyDeleted(Group group, HashSet<FileId> deleted)
    {
        if (deleted.Count == 0) return;
        int oldCount = group.Items.Count;
        group.Items = group.Items.Where(i => !deleted.Contains(i.FileId)).ToList();
        int newCount = group.Items.Count > 1 ? group.Items.Count : 0;
        _totalDuplicateFiles = Math.Max(0, _totalDuplicateFiles + Math.Max(0, newCount - 1) - Math.Max(0, oldCount - 1));
        _totalReclaimable = Math.Max(0, _totalReclaimable + Math.Max(0, newCount - 1) * group.FileSize - Math.Max(0, oldCount - 1) * group.FileSize);
        DupSet(group.Id).ExceptWith(deleted);
        if (group.Items.Count <= 1)
        {
            int index = _groups.IndexOf(group);
            _groups.Remove(group);
            _dupSelected.Remove(group.Id);
            _totalGroups = Math.Max(0, _totalGroups - 1);
            if (_selectedGroupId == group.Id) _selectedGroupId = (_groups.ElementAtOrDefault(index) ?? _groups.ElementAtOrDefault(index - 1))?.Id;
        }
        else
        {
            group.FileCount = group.Items.Count;
            group.TotalSize = group.Items.Count * group.FileSize;
        }
        PublishStatuses();
        Render();
    }

    async Task DeleteAllDuplicates()
    {
        if (await _vm.DeleteAllDuplicates(_totalDuplicateFiles, _totalReclaimable)) await TriggerDedup(force: true);
    }

    // ---------------------------------------------------------------------------------
    // Similar photos
    // ---------------------------------------------------------------------------------

    void ResetSimilar()
    {
        _similarGroups = [];
        _similarTotal = _similarPhotoCount = _similarPhotoBytes = 0;
        _similarSelected.Clear();
        _selectedSimilarId = null;
        _similarScanned = false;
        _similarError = false;
        _similarLoadedScope = "";
        _eligibleCount = 0;
    }

    (QueryParams? P, CollectionId? Collection, List<FileId>? Ids) SimilarScope()
    {
        var (p, collection, ids, _) = _vm.DedupScope();
        return ids is null ? (p, collection, null) : (null, null, ids);
    }

    async Task<List<FileId>?> SmartIds()
    {
        var query = _vm.Query;
        if (query.Source != QuerySource.Smart) return null;
        return await Task.Run(() => { try { return query.FileIds(); } catch { return []; } });
    }

    async Task OpenSimilarTab(bool forceReload = false)
    {
        Settings.ActiveTab = "similar";
        var scope = _similarKey;
        _similarLoading = true;
        if (!_similarScanned) _eligibleLoading = true;
        Render();
        if (_dedupLoading) return;
        if (forceReload) _similarLoadedScope = "";
        _similarError = false;
        try
        {
            var status = await Task.Run(Similar.GetStatus);
            if (scope != _similarKey) return;
            if (status.ScopeKey == _similarKey && (status.State == "running" || status.IsScanning))
            {
                _similarStatus = status;
                _eligibleLoading = false;
                Render();
                return;
            }
            if (_similarLoadedScope != _similarKey) await FetchSimilarGroups();
            if (scope != _similarKey || _similarError)
            {
                _similarLoading = _eligibleLoading = false;
                Render();
                return;
            }
            bool persisted = await Task.Run(() => Similar.HasScan(scope));
            _similarScanned = _similarGroups.Count > 0 || (status.ScopeKey == _similarKey && status.State == "finished") || persisted;
            if (_similarScanned)
            {
                _similarLoading = _eligibleLoading = false;
                Render();
                return;
            }
            var (p, collection, ids) = SimilarScope();
            ids ??= await SmartIds();
            _eligibleCount = await Task.Run(() => Similar.EligibleCount(ids is null ? p : null, ids is null ? collection : null, ids));
        }
        catch (Exception e)
        {
            Log.Error($"Similar tab failed: {e.Message}");
            _similarError = true;
        }
        if (scope == _similarKey)
        {
            _similarLoading = false;
            _eligibleLoading = false;
            Render();
        }
    }

    async Task FetchSimilarGroups(bool append = false)
    {
        var scope = _similarKey;
        long offset = append ? _similarGroups.Count : 0;
        try
        {
            var page = await Task.Run(() => Similar.ListGroups(scope, SimilarPageSize, offset));
            if (scope != _similarKey) return;
            var items = page.GetValueOrDefault("items") as List<object?> ?? [];
            var groups = items.OfType<Dictionary<string, object?>>().Select(d => new Group
            {
                Id = Convert.ToInt64(d["id"]),
                FileCount = Convert.ToInt64(d["file_count"]),
                Representative = d.GetValueOrDefault("representative") as AFile,
            }).ToList();
            _similarGroups = append ? [.. _similarGroups, .. groups] : groups;
            _similarTotal = Convert.ToInt64(page.GetValueOrDefault("total") ?? 0L);
            if (!append)
            {
                var overview = await Task.Run(() => Similar.GetOverview(scope));
                _similarPhotoCount = Convert.ToInt64(overview.GetValueOrDefault("total_files") ?? 0L);
                _similarPhotoBytes = Convert.ToInt64(overview.GetValueOrDefault("total_size") ?? 0L);
                _selectedSimilarId = _similarGroups.FirstOrDefault()?.Id;
                if (_similarGroups.FirstOrDefault() is { } first) await LoadSimilarGroup(first);
            }
            _similarLoadedScope = scope;
            _similarError = false;
        }
        catch (Exception e)
        {
            Log.Error($"Similar groups failed: {e.Message}");
            if (scope == _similarKey) _similarError = true;
        }
        Render();
    }

    async Task LoadSimilarGroup(Group group)
    {
        var scope = _similarKey;
        var detail = await Task.Run(() => Similar.GetGroup(group.Id, scope));
        group.Items = (detail.GetValueOrDefault("items") as List<object?> ?? []).OfType<Dictionary<string, object?>>().Select(d => new Item
        {
            FileId = new FileId(Convert.ToInt64(d["file_id"])),
            IsKeep = Convert.ToInt64(d["is_keep"]) == 1,
            File = d.GetValueOrDefault("file") as AFile,
        }).ToList();
        group.Detailed = true;
        if (!_similarSelected.ContainsKey(group.Id))
            _similarSelected[group.Id] = group.Items.Where(i => !i.IsKeep).Select(i => i.FileId).ToHashSet();
    }

    async Task SelectSimilarGroup(Group group)
    {
        _selectedSimilarId = group.Id;
        try { await LoadSimilarGroup(group); }
        catch
        {
            _similarError = true;
        }
        Render();
        if (group.Representative?.Id is { } id) SelectFile(id);
    }

    async Task StartSimilar(bool reanalyze = false)
    {
        if (_dedupLoading || _similarLoading) return;
        if (_eligibleCount > LargeSimilarThreshold)
        {
            bool ok = await Services.Dialogs.Confirm(L.Get("info_panel.dedup.tabs.similar"),
                L.T("info_panel.dedup.similar.large_scan_confirm", ("count", Fmt.Number(_eligibleCount))),
                L.Get("info_panel.dedup.similar.analyze_confirm"));
            if (!ok) return;
        }
        if (reanalyze) ResetSimilar();
        _similarLoading = true;
        Render();
        try
        {
            var scope = _similarKey;
            long version = long.TryParse(scope[(scope.LastIndexOf(':') + 1)..], out var v) ? v : 0;
            var (p, collection, ids) = SimilarScope();
            ids ??= await SmartIds();
            float threshold = Threshold;
            await Task.Run(() => Similar.StartScan(scope, version, threshold, ids is null ? p : null, ids is null ? collection : null, ids));
        }
        catch (Exception e)
        {
            Log.Error($"Similar scan failed: {e.Message}");
            _similarLoading = false;
            _similarError = true;
            Render();
        }
    }

    async Task ReanalyzeSimilar()
    {
        if (_dedupLoading || _similarLoading) return;
        var (p, collection, ids) = SimilarScope();
        ids ??= await SmartIds();
        try { _eligibleCount = await Task.Run(() => Similar.EligibleCount(ids is null ? p : null, ids is null ? collection : null, ids)); }
        catch
        {
            _similarError = true;
            Render();
            return;
        }
        await StartSimilar(reanalyze: true);
    }

    Group? ActiveSimilar => _similarGroups.FirstOrDefault(g => g.Id == _selectedSimilarId && g.Detailed);

    HashSet<FileId> SimilarSet(long groupId) => _similarSelected.TryGetValue(groupId, out var s) ? s : _similarSelected[groupId] = [];

    async Task SetSimilarKeep(Group group, FileId fileId)
    {
        try { await Task.Run(() => Similar.SetKeep(group.Id, fileId, _similarKey)); }
        catch (Exception e)
        {
            Toast.Error(e.Message);
            return;
        }
        foreach (var item in group.Items) item.IsKeep = item.FileId == fileId;
        group.Representative = group.Items.FirstOrDefault(i => i.IsKeep)?.File ?? group.Representative;
        group.Items = group.Items.OrderByDescending(i => i.IsKeep).ToList();
        SimilarSet(group.Id).Remove(fileId);
        SelectFile(fileId);
        Render();
    }

    async Task DeleteSelectedSimilar(Group group)
    {
        var set = SimilarSet(group.Id);
        var files = group.Items.Where(i => !i.IsKeep && set.Contains(i.FileId) && i.File is not null).Select(i => i.File!).ToList();
        var deleted = await _vm.DeleteDedupFiles(files, files.Sum(f => f.Size), similar: true);
        if (deleted.Count == 0) return;
        group.Items = group.Items.Where(i => !deleted.Contains(i.FileId)).ToList();
        set.ExceptWith(deleted);
        var overview = await Task.Run(() => Similar.GetOverview(_similarKey));
        _similarPhotoCount = Convert.ToInt64(overview.GetValueOrDefault("total_files") ?? 0L);
        _similarPhotoBytes = Convert.ToInt64(overview.GetValueOrDefault("total_size") ?? 0L);
        if (group.Items.Count < 2)
        {
            int index = _similarGroups.IndexOf(group);
            _similarGroups.Remove(group);
            _similarSelected.Remove(group.Id);
            var next = _similarGroups.ElementAtOrDefault(index) ?? _similarGroups.ElementAtOrDefault(index - 1);
            _selectedSimilarId = next?.Id;
            if (next is not null) await SelectSimilarGroup(next);
        }
        else group.FileCount = group.Items.Count;
        Render();
    }

    void CompareSimilar(Group group)
    {
        var set = SimilarSet(group.Id);
        var keep = group.Items.FirstOrDefault(i => i.IsKeep)?.File;
        if (keep is null) return;
        var files = new[] { keep }.Concat(group.Items.Where(i => !i.IsKeep && set.Contains(i.FileId)).Select(i => i.File).OfType<AFile>())
            .Where(f => f.FileType is 1 or 3).Select(f => new FileItem(f)).ToList();
        if (files.Count >= 2 && TopLevel.GetTopLevel(this) is Window owner) ImageViewerWindow.OpenCompare(owner, _vm, files);
    }

    async Task SetCulling(Item item, int flag)
    {
        if (item.File is not { } file) return;
        int previous = file.CullingFlag ?? 0;
        file.CullingFlag = flag;
        Render();
        try { await Task.Run(() => AFile.UpdateColumn(item.FileId, "culling_flag", flag)); }
        catch
        {
            file.CullingFlag = previous;
            Render();
            return;
        }
        if (_vm.FileAt(await _vm.ResolveFileIndex(item.FileId)) is { } loaded)
        {
            loaded.File.CullingFlag = flag;
            loaded.Touch();
        }
    }

    // ---------------------------------------------------------------------------------
    // Navigation
    // ---------------------------------------------------------------------------------

    async void SelectFile(FileId fileId, bool preview = false)
    {
        int index = await _vm.ResolveFileIndex(fileId);
        if (index < 0) return;
        _vm.SelectIndex(index, center: true);
        if (preview) _vm.ItemDoubleClicked(index, KeyModifiers.None);
    }

    Bitmap? Thumb(FileId id)
    {
        if (_thumbs.TryGetValue(id, out var bitmap)) return bitmap;
        if (_thumbLoading.Add(id))
        {
            _ = ThumbnailLoader.Instance.LoadAsync(id).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                _thumbs[id] = t.IsCompletedSuccessfully ? t.Result : null;
                _thumbLoading.Remove(id);
                if (!_disposed) ScheduleRender();
            }));
        }
        return null;
    }

    DispatcherTimer? _renderTimer;

    void ScheduleRender()
    {
        _renderTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(60), DispatcherPriority.Background, (_, _) =>
        {
            _renderTimer!.Stop();
            Render();
        });
        _renderTimer.Stop();
        _renderTimer.Start();
    }

    // ---------------------------------------------------------------------------------
    // Rendering
    // ---------------------------------------------------------------------------------

    static TextBlock Caption(string text) => new() { Text = text.ToUpperInvariant(), Classes = { "caption" } };

    static Button Action(string text, string? icon, Action click, bool enabled = true, bool danger = false, bool primary = false)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        if (icon is not null) content.Children.Add(new Icon { Kind = icon, Width = 14, Height = 14 });
        content.Children.Add(new TextBlock { Text = text, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        var b = new Button { Classes = { primary ? "btn" : "sidebar", "compact", "action" }, Margin = new Thickness(0, 0, 4, 4), Padding = new Thickness(8, 0), Content = content, IsEnabled = enabled, MinHeight = 32 };
        if (primary) b.Classes.Add("primary");
        if (danger) b.Classes.Add("danger");
        b.Click += (_, _) => click();
        return b;
    }

    Control Centered(params Control[] children)
    {
        var stack = new StackPanel { Spacing = 12, MaxWidth = 260, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        foreach (var c in children) stack.Children.Add(c);
        return stack;
    }

    static TextBlock Muted(string text, double size = 12) => new() { Text = text, FontSize = size, Opacity = 0.3, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };

    void Render()
    {
        if (_disposed) return;
        _tabs.Children.Clear();
        foreach (var (key, tab) in new[] { ("info_panel.dedup.tabs.exact", "duplicates"), ("info_panel.dedup.tabs.similar", "similar") })
        {
            var t = tab;
            var b = new Button { Classes = { "tab" }, Content = L.Get(key) };
            b.Classes.Set("active", ActiveTab == t);
            b.Click += (_, _) =>
            {
                if (t == "similar") _ = OpenSimilarTab();
                else
                {
                    Settings.ActiveTab = "duplicates";
                    if (ActiveGroup?.Keep is { } keep) SelectFile(keep.FileId);
                    Render();
                }
            };
            _tabs.Children.Add(b);
        }
        _refresh.Tooltip = L.Get(ActiveTab == "duplicates" ? "info_panel.dedup.rescan" : "info_panel.dedup.similar.reanalyze");
        _refresh.IsEnabled = ActiveTab == "duplicates" ? !_dedupLoading : !_dedupLoading && !_similarLoading && _similarScanned;
        _body.Children.Clear();
        _body.Children.Add(ActiveTab == "duplicates" ? RenderDuplicates() : RenderSimilar());
    }

    Control Spinner(string text, double? progress = null, Action? cancel = null)
    {
        var items = new List<Control> { new ProgressBar { IsIndeterminate = progress is null, Value = progress ?? 0, Maximum = 1, Width = 200 }, Muted(text) };
        if (cancel is not null) items.Add(Action(L.Get("info_panel.dedup.similar.cancel"), null, cancel));
        return Centered([.. items]);
    }

    Control RenderDuplicates()
    {
        if (_dedupLoading) return Spinner(L.Get("info_panel.dedup.scanning"));
        if (_dedupError)
            return Centered(Muted(L.Get("info_panel.dedup.error_title")), Muted(L.Get("info_panel.dedup.error_desc")),
                Action(L.Get("info_panel.dedup.rescan"), "refresh", () => _ = TriggerDedup(true), primary: true));
        if (_groups.Count == 0) return Centered(Muted(L.Get("info_panel.dedup.empty_title"), 13));

        var root = new DockPanel();
        // Summary + delete all.
        var summaryText = new StackPanel();
        summaryText.Children.Add(Caption(L.Get("info_panel.dedup.reclaimable_size")));
        summaryText.Children.Add(new TextBlock { Text = L.T("info_panel.dedup.removable_copies_summary", ("count", Fmt.Number(_totalDuplicateFiles)), ("size", Fmt.FileSize(_totalReclaimable))), FontSize = 12, Opacity = 0.6 });
        var deleteAll = Action(L.Get("info_panel.dedup.delete_all"), "trash", () => _ = DeleteAllDuplicates(), _totalDuplicateFiles > 0, danger: true);
        var summary = new DockPanel();
        DockPanel.SetDock(deleteAll, Dock.Right);
        summary.Children.Add(deleteAll);
        summary.Children.Add(summaryText);
        var summaryBox = SummaryBox(summary);
        DockPanel.SetDock(summaryBox, Dock.Top);
        root.Children.Add(summaryBox);

        var active = ActiveGroup;
        root.Children.Add(SplitView(
            GroupGrid(L.Get("info_panel.dedup.groups_title"), _totalGroups, _groups, g => g.Keep?.FileId ?? g.Items.FirstOrDefault()?.FileId, g =>
            {
                _selectedGroupId = g.Id;
                if (g.Keep is { } keep) SelectFile(keep.FileId);
                Render();
            }, _selectedGroupId, showSize: true),
            active is null ? null : GroupDetail(active, similar: false)));
        return root;
    }

    Control RenderSimilar()
    {
        if (_similarLoading)
        {
            var label = _similarStatus.Phase switch
            {
                "preparing" => L.Get("info_panel.dedup.similar.preparing"),
                "finding_matches" => L.Get("info_panel.dedup.similar.finding_matches"),
                "building_sets" => L.Get("info_panel.dedup.similar.building_sets"),
                _ => L.Get("info_panel.dedup.similar.analyzing"),
            };
            double? progress = _similarStatus.Total > 0 ? (double)_similarStatus.Current / _similarStatus.Total : null;
            return Spinner(label, progress, () => Similar.Cancel());
        }
        if (_similarError)
            return Centered(Muted(L.Get("info_panel.dedup.similar.error_title")), Action(L.Get("info_panel.dedup.rescan"), "refresh", () => _ = OpenSimilarTab(true), primary: true));
        if (_similarGroups.Count == 0)
        {
            if (_similarScanned || (!_eligibleLoading && _eligibleCount == 0)) return Centered(Muted(L.Get("info_panel.dedup.similar.empty_title"), 13));
            return Centered(Muted(L.Get("info_panel.dedup.similar.description"), 13),
                Action(_eligibleLoading ? L.Get("tooltip.loading") : L.T("info_panel.dedup.similar.analyze", ("count", Fmt.Number(_eligibleCount))), null,
                    () => _ = StartSimilar(), !_dedupLoading && !_eligibleLoading && _eligibleCount > 0, primary: true));
        }
        var root = new DockPanel();
        var summaryText = new StackPanel();
        summaryText.Children.Add(Caption(L.Get("info_panel.dedup.similar.results")));
        summaryText.Children.Add(new TextBlock { Text = L.T("info_panel.dedup.similar_photos_summary", ("count", Fmt.Number(_similarPhotoCount)), ("size", Fmt.FileSize(_similarPhotoBytes))), FontSize = 12, Opacity = 0.6 });
        var summaryBox = SummaryBox(summaryText);
        DockPanel.SetDock(summaryBox, Dock.Top);
        root.Children.Add(summaryBox);
        var grid = GroupGrid(L.Get("info_panel.dedup.similar.groups_title"), _similarTotal, _similarGroups, g => g.Representative?.Id, g => _ = SelectSimilarGroup(g), _selectedSimilarId, showSize: false,
            loadMore: _similarGroups.Count < _similarTotal ? () => _ = FetchSimilarGroups(append: true) : null);
        root.Children.Add(SplitView(grid, ActiveSimilar is { } g ? GroupDetail(g, similar: true) : null));
        return root;
    }

    static Border SummaryBox(Control child)
    {
        var b = new Border { Padding = new Thickness(12, 8), Margin = new Thickness(0, 0, 0, 8), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = child };
        b.Bind(Border.BackgroundProperty, b.GetResourceObservable("Base100_30Brush"));
        b.Bind(Border.BorderBrushProperty, b.GetResourceObservable("BaseContent10Brush"));
        return b;
    }

    Control SplitView(Control top, Control? bottom)
    {
        if (bottom is null) return top;
        double percent = Math.Clamp(Settings.DuplicateSetsHeight, 20, 80);
        var grid = new Grid { RowDefinitions = new RowDefinitions($"{percent}*,4,{100 - percent}*") };
        var splitter = new Border { Classes = { "splitter" }, Cursor = new Cursor(StandardCursorType.SizeNorthSouth), Margin = new Thickness(-8, 0) };
        bool dragging = false;
        splitter.PointerPressed += (_, e) =>
        {
            dragging = true;
            e.Pointer.Capture(splitter);
            splitter.Classes.Add("dragging");
        };
        splitter.PointerMoved += (_, e) =>
        {
            if (!dragging || grid.Bounds.Height <= 0) return;
            double p = Math.Clamp(e.GetPosition(grid).Y / grid.Bounds.Height * 100, 20, 80);
            grid.RowDefinitions[0].Height = new GridLength(p, GridUnitType.Star);
            grid.RowDefinitions[2].Height = new GridLength(100 - p, GridUnitType.Star);
        };
        splitter.PointerReleased += (_, e) =>
        {
            if (!dragging) return;
            dragging = false;
            e.Pointer.Capture(null);
            splitter.Classes.Remove("dragging");
            Settings.DuplicateSetsHeight = Math.Round(grid.RowDefinitions[0].Height.Value, 1);
        };
        Grid.SetRow(splitter, 1);
        Grid.SetRow(bottom, 2);
        grid.Children.Add(top);
        grid.Children.Add(splitter);
        grid.Children.Add(bottom);
        return grid;
    }

    Control GroupGrid(string title, long total, List<Group> groups, Func<Group, FileId?> cover, Action<Group> select, long? selectedId, bool showSize, Action? loadMore = null)
    {
        var head = new DockPanel { Margin = new Thickness(4, 8, 4, 8) };
        var badge = new Border { Classes = { "badge" }, Child = new TextBlock { Text = Fmt.Number(total) } };
        DockPanel.SetDock(badge, Dock.Right);
        head.Children.Add(badge);
        head.Children.Add(Caption(title));
        var wrap = new WrapPanel { ItemWidth = 84, ItemHeight = 84, Margin = new Thickness(4, 0) };
        foreach (var group in groups.Take(400))
        {
            var g = group;
            var tile = new Button { Classes = { "sidebar" }, Margin = new Thickness(2), Padding = new Thickness(0), MinHeight = 0, Width = 80, Height = 80, ClipToBounds = true,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
            var panel = new Panel();
            if (cover(g) is { } coverId && Thumb(coverId) is { } thumb) panel.Children.Add(new Image { Source = thumb, Stretch = Stretch.UniformToFill });
            else
            {
                var placeholder = new Border();
                placeholder.Bind(Border.BackgroundProperty, placeholder.GetResourceObservable("BaseContent5Brush"));
                panel.Children.Add(placeholder);
            }
            var count = new Border { Classes = { "thumb-badge" }, Margin = new Thickness(4), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = new TextBlock { Text = Fmt.Number(g.FileCount) } };
            panel.Children.Add(count);
            if (showSize)
            {
                var info = new TextBlock { Text = Fmt.FileSize(g.FileSize), FontSize = 10, Foreground = Brushes.White, Margin = new Thickness(6, 0, 0, 4), VerticalAlignment = VerticalAlignment.Bottom, IsVisible = g.Id == selectedId };
                panel.Children.Add(info);
                tile.PointerEntered += (_, _) => info.IsVisible = true;
                tile.PointerExited += (_, _) => info.IsVisible = g.Id == selectedId;
            }
            tile.Content = panel;
            if (g.Id == selectedId)
            {
                tile.BorderThickness = new Thickness(2);
                tile.Bind(Button.BorderBrushProperty, tile.GetResourceObservable("PrimaryBrush"));
            }
            tile.Click += (_, _) => select(g);
            wrap.Children.Add(tile);
        }
        var scroll = new ScrollViewer { Content = wrap, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        if (loadMore is not null)
            scroll.ScrollChanged += (_, _) =>
            {
                if (scroll.Offset.Y + scroll.Viewport.Height >= scroll.Extent.Height - 24) loadMore();
            };
        var root = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        root.Children.Add(scroll);
        return root;
    }

    Control GroupDetail(Group group, bool similar)
    {
        var set = similar ? SimilarSet(group.Id) : DupSet(group.Id);
        var candidates = group.Items.Where(i => !i.IsKeep).ToList();
        var chosen = candidates.Where(i => set.Contains(i.FileId)).ToList();
        long chosenBytes = chosen.Sum(i => i.File?.Size ?? 0);
        bool allSelected = candidates.Count > 0 && candidates.All(i => set.Contains(i.FileId));

        var head = new DockPanel { Margin = new Thickness(4, 8) };
        if (chosen.Count > 0)
        {
            var info = new TextBlock { Text = $"{L.T("toolbar.filter.select_count", ("count", Fmt.Number(chosen.Count)))} · {Fmt.FileSize(chosenBytes)}", FontSize = 10, FontWeight = FontWeight.SemiBold, Opacity = 0.3 };
            DockPanel.SetDock(info, Dock.Right);
            head.Children.Add(info);
        }
        head.Children.Add(Caption(L.Get("info_panel.dedup.actions_title")));

        var actions = new WrapPanel();
        actions.Children.Add(Action(L.Get(allSelected ? "menu.select.none" : "menu.select.all"), allSelected ? "checkbox-unchecked" : "checkbox-checked", () =>
        {
            set.Clear();
            if (!allSelected) set.UnionWith(candidates.Select(i => i.FileId));
            Render();
        }));
        if (similar)
            actions.Children.Add(Action(L.Get("info_panel.dedup.compare"), chosen.Count >= 2 ? "layout-split-4" : "layout-split", () => CompareSimilar(group),
                chosen.Count > 0 && group.Items.Any(i => i.IsKeep)));
        actions.Children.Add(Action(L.Get("info_panel.dedup.delete_selected"), "trash", () => _ = similar ? DeleteSelectedSimilar(group) : DeleteSelectedDuplicates(group),
            chosen.Count > 0, danger: true));

        var list = new StackPanel { Spacing = 8 };
        var activeId = _vm.SelectedFile?.Id;
        foreach (var item in group.Items)
            list.Children.Add(ItemRow(group, item, set, similar, item.FileId == activeId));

        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(head);
        stack.Children.Add(actions);
        stack.Children.Add(list);
        return new ScrollViewer { Content = stack, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 4, 0) };
    }

    Control ItemRow(Group group, Item item, HashSet<FileId> set, bool similar, bool active)
    {
        var f = item.File;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("20,Auto,*,64"), ColumnSpacing = 8 };
        if (!item.IsKeep)
        {
            var check = new CheckBox { IsChecked = set.Contains(item.FileId), MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
            check.Click += (_, e) =>
            {
                if (!set.Remove(item.FileId)) set.Add(item.FileId);
                e.Handled = true;
                Render();
            };
            grid.Children.Add(check);
        }
        var thumb = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(6), ClipToBounds = true };
        thumb.Bind(Border.BackgroundProperty, thumb.GetResourceObservable("BaseContent5Brush"));
        if (Thumb(item.FileId) is { } bitmap) thumb.Child = new Image { Source = bitmap, Stretch = Stretch.UniformToFill };
        Grid.SetColumn(thumb, 1);
        grid.Children.Add(thumb);

        var text = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = f?.Name ?? "", FontSize = 12, FontWeight = FontWeight.SemiBold, Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis });
        if (!similar && f?.FilePath is { } path)
        {
            var folder = Fmt.FolderPath(path);
            var root = f.AlbumId is { } aid ? _albumRoots.GetValueOrDefault(aid, "") : "";
            var label = f.AlbumName ?? (root.Length > 0 ? Fmt.FolderName(root) : "");
            var crumb = Fmt.FolderBreadcrumb(folder, root, label);
            var t = new TextBlock { Text = crumb, FontSize = 11, Opacity = 0.3, TextTrimming = TextTrimming.CharacterEllipsis };
            ToolTip.SetTip(t, crumb);
            text.Children.Add(t);
        }
        var dims = f?.Width is > 0 && f.Height is > 0 ? $"{f.Width} × {f.Height}" : "—";
        text.Children.Add(new TextBlock { Text = $"{dims} · {Fmt.FileSize(f?.Size ?? 0)}", FontSize = 11, Opacity = 0.3, TextTrimming = TextTrimming.CharacterEllipsis });
        if (f?.ModifiedAt is not null)
            text.Children.Add(new TextBlock { Text = $"{L.Get("file_info.modified_at")}: {Fmt.Timestamp(f.ModifiedAt, L.Get("format.date_time"))}", FontSize = 11, Opacity = 0.3 });
        Grid.SetColumn(text, 2);
        grid.Children.Add(text);

        var side = new StackPanel { Spacing = 2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var keep = new IconButton { Icon = item.IsKeep ? "lock" : "unlock", Size = IconButtonSize.Small, IsSelected = item.IsKeep,
            Tooltip = L.Get(item.IsKeep ? "info_panel.dedup.keep_label" : "info_panel.dedup.unkeep_label"), HorizontalAlignment = HorizontalAlignment.Center };
        keep.Click += (_, e) =>
        {
            e.Handled = true;
            if (item.IsKeep) return;
            _ = similar ? SetSimilarKeep(group, item.FileId) : SetKeep(group, item.FileId);
        };
        side.Children.Add(keep);
        if (similar)
        {
            var flags = new StackPanel { Orientation = Orientation.Horizontal };
            int current = f?.CullingFlag ?? 0;
            foreach (var (flag, icon, key) in new[] { (1, "flag-fill", "culling.picks"), (2, "flag-off", "culling.rejected"), (0, "flag", "culling.unreviewed") })
            {
                int value = flag;
                var b = new IconButton { Icon = icon, Size = IconButtonSize.Small, Tooltip = L.Get(key) };
                if (current == value && value > 0) b.Bind(IconButton.ForegroundProperty, b.GetResourceObservable(value == 2 ? "ErrorBrush" : "PrimaryBrush"));
                b.Click += (_, e) =>
                {
                    e.Handled = true;
                    _ = SetCulling(item, value);
                };
                flags.Children.Add(b);
            }
            side.Children.Add(flags);
        }
        Grid.SetColumn(side, 3);
        grid.Children.Add(side);

        var row = new Border { Padding = new Thickness(10), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = grid, Cursor = new Cursor(StandardCursorType.Hand), Background = Brushes.Transparent };
        row.Bind(Border.BorderBrushProperty, row.GetResourceObservable(active ? "Primary50Brush" : "BaseContent10Brush"));
        if (active) row.Bind(Border.BackgroundProperty, row.GetResourceObservable("Primary20Brush"));
        row.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(row).Properties.IsLeftButtonPressed) return;
            SelectFile(item.FileId, preview: e.ClickCount == 2);
        };
        return row;
    }
}
