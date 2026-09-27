using Avalonia.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Models;
using Photo.Desktop.Services;

namespace Photo.Desktop.ViewModels;

public sealed partial class ContentViewModel
{
    readonly HashSet<FileId> _selectedIds = [];
    readonly Dictionary<string, long> _groupSelectedCounts = new();
    int _lastSelectedIndex = -1;
    int _keyboardAnchor = -1;

    [ObservableProperty] public partial bool SelectMode { get; set; }
    [ObservableProperty] public partial long SelectedCount { get; set; }
    [ObservableProperty] public partial long SelectedSize { get; set; }
    [ObservableProperty] public partial bool QuickViewVisible { get; set; }
    [ObservableProperty] public partial bool IsSlideShow { get; set; }
    [ObservableProperty] public partial bool QuickViewZoomFit { get; set; } = true;
    [ObservableProperty] public partial bool FilmstripZoomFit { get; set; } = true;
    /// <summary>Bumped whenever selection flags change (views re-render checkboxes / counts).</summary>
    [ObservableProperty] public partial int SelectionVersion { get; set; }

    public IReadOnlySet<FileId> SelectedIds => _selectedIds;
    public long GroupSelectedCount(string groupId) => _groupSelectedCounts.GetValueOrDefault(groupId);

    void InitSelection()
    {
        Settings.RightPanel.PropertyChanged += (_, _) => OnPropertyChanged(nameof(RightPanelContent));
    }

    public bool IsFilmstripView => Settings.Settings.Grid.ViewMode == "filmstrip";
    public bool IsMapView => Settings.Settings.Grid.ViewMode == "map";
    public bool IsGridView => Settings.Settings.Grid.ViewMode == "grid";

    /// <summary>"selection" | "dedup" | "info" | null (rightPanelContent).</summary>
    public string? RightPanelContent => SelectMode ? "selection" : !Settings.RightPanel.Show ? null : Settings.RightPanel.Mode == "dedup" ? "dedup" : "info";

    public bool IsInfoPanelOpen => Settings.RightPanel.Show && Settings.RightPanel.Mode == "info";
    public bool IsDedupPanelOpen => Settings.RightPanel.Show && Settings.RightPanel.Mode == "dedup";

    partial void OnSelectModeChanged(bool value)
    {
        OnPropertyChanged(nameof(RightPanelContent));
        SelectionVersion++;
    }

    void OnViewModeChanged()
    {
        StopSlideShow();
        if (IsMapView && SelectMode) SetSelectMode(false);
        OnPropertyChanged(nameof(IsFilmstripView));
        OnPropertyChanged(nameof(IsMapView));
        OnPropertyChanged(nameof(IsGridView));
        // Grouping is disabled in the filmstrip; reload so rows match.
        ScheduleUpdate(true, preserveIndex: true);
    }

    // ---------------------------------------------------------------------------------
    // Grid size (thumbnailProfiles.ts)
    // ---------------------------------------------------------------------------------

    static (double Min, double Max) Profile(int thumbnailSize) => thumbnailSize switch
    {
        256 => (60, 180),
        1024 => (240, 720),
        _ => (120, 360),
    };

    public double GridSize
    {
        get
        {
            var (min, max) = Profile(Settings.Settings.ThumbnailSize);
            return Math.Round(min + Math.Clamp(Settings.Settings.Grid.SizePosition, 0, 1) * (max - min));
        }
    }

    public void SetGridSize(double size)
    {
        var (min, max) = Profile(Settings.Settings.ThumbnailSize);
        size = Math.Clamp(size, min, max);
        Settings.Settings.Grid.SizePosition = (size - min) / (max - min);
        OnPropertyChanged(nameof(GridSize));
    }

    // ---------------------------------------------------------------------------------
    // Selection
    // ---------------------------------------------------------------------------------

    void ResetSelectionForListUpdate()
    {
        foreach (var item in _files) if (item is not null) item.IsSelected = false;
        if (!SelectMode)
        {
            _selectedIds.Clear();
            SelectedCount = 0;
            SelectedSize = 0;
        }
        ResetGroupSelection();
        SelectionVersion++;
    }

    void ResetGroupSelection() => _groupSelectedCounts.Clear();

    void ApplySelection(FileItem item, bool selected)
    {
        if (item.IsSelected == selected) return;
        item.IsSelected = selected;
        if (selected)
        {
            if (_selectedIds.Add(item.Id))
            {
                SelectedCount++;
                SelectedSize += item.Size;
                if (_fileGroup.TryGetValue(item.Id, out var group)) _groupSelectedCounts[group] = _groupSelectedCounts.GetValueOrDefault(group) + 1;
            }
        }
        else if (_selectedIds.Remove(item.Id))
        {
            SelectedCount = Math.Max(0, SelectedCount - 1);
            SelectedSize = Math.Max(0, SelectedSize - item.Size);
            if (_fileGroup.TryGetValue(item.Id, out var group)) _groupSelectedCounts[group] = Math.Max(0, _groupSelectedCounts.GetValueOrDefault(group) - 1);
        }
    }

    void SetItemSelected(int index, bool selected)
    {
        if (FileAt(index) is { } item) ApplySelection(item, selected);
    }

    void ClearSelectionFlags()
    {
        foreach (var item in _files) if (item is not null) item.IsSelected = false;
        _selectedIds.Clear();
        _groupSelectedCounts.Clear();
        SelectedCount = 0;
        SelectedSize = 0;
        SelectionVersion++;
    }

    public void SetSelectMode(bool value)
    {
        if (IsScanStreamingMode) return;
        SelectMode = value;
        if (!value)
        {
            ClearSelectionFlags();
            _lastSelectedIndex = -1;
        }
        else
        {
            QuickViewVisible = false;
            StopSlideShow();
            Settings.RightPanel.Show = false;
        }
    }

    public List<FileItem> LoadedSelectedItems() => _files.Where(f => f is { IsSelected: true }).Cast<FileItem>().ToList();

    /// <summary>
    /// Every selected file, loading unloaded ones (selection may include files never scrolled into view).
    /// Returns null (and toasts) when they cannot be loaded.
    /// </summary>
    public async Task<List<FileItem>?> SelectedItemsForAction()
    {
        var loaded = LoadedSelectedItems();
        if (_selectedIds.Count <= loaded.Count) return loaded;
        var all = await LoadAll();
        var items = all.Where(f => _selectedIds.Contains(f.Id)).ToList();
        foreach (var item in items) item.IsSelected = true;
        if (items.Count < _selectedIds.Count)
        {
            // Ids selected through group/select-all that are not in the list anymore.
            var missing = _selectedIds.Except(items.Select(i => i.Id)).ToList();
            var extra = await Task.Run(() => { try { return AFile.GetFilesByIds(missing); } catch { return []; } });
            items.AddRange(extra.Select(f => new FileItem(f) { IsSelected = true }));
        }
        if (items.Count == 0 && _selectedIds.Count > 0)
        {
            Toast.Error(L.Get("info_panel.selection_load_failed"));
            return null;
        }
        return items;
    }

    /// <summary>Files an action applies to: the selection in select mode, else the focused file.</summary>
    public async Task<List<FileItem>> ActionItems()
    {
        if (SelectMode) return SelectedCount > 0 ? await SelectedItemsForAction() ?? [] : [];
        return SelectedFile is { } file ? [file] : [];
    }

    async Task<bool> EnsureRangeLoaded(int start, int end)
    {
        start = Math.Max(0, Math.Min(start, end));
        end = Math.Min(_files.Length - 1, Math.Max(start, end));
        bool missing = false;
        for (int i = start; i <= end; i++) if (_files[i] is null) { missing = true; break; }
        if (!missing) return true;
        IsProcessing = true;
        try
        {
            if (IsGrouped) await FetchGroupedRows(RowOfFileIndex(start) is var rs and >= 0 ? rs : start, (RowOfFileIndex(end) is var re and >= 0 ? re : end + Groups.Count) + 1);
            else await FetchFiles(start, end + 1);
        }
        finally { IsProcessing = false; }
        for (int i = start; i <= end; i++) if (_files[i] is null) return false;
        return true;
    }

    /// <summary>Click on a thumbnail (handleItemClicked).</summary>
    public async Task ItemClicked(int index, KeyModifiers modifiers)
    {
        if (FileAt(index) is null) return;
        bool shift = modifiers.HasFlag(KeyModifiers.Shift);
        bool toggle = modifiers.HasFlag(KeyModifiers.Control) || modifiers.HasFlag(KeyModifiers.Meta);

        if (!SelectMode && shift && SelectedIndex >= 0 && SelectedIndex != index)
        {
            await SelectRange(SelectedIndex, index);
            return;
        }
        if (!SelectMode && toggle && SelectedIndex >= 0)
        {
            int anchor = SelectedIndex;
            SetSelectMode(true);
            SetItemSelected(anchor, true);
            SelectedIndex = index;
            if (index != anchor) await ToggleItemSelection(index);
            SelectionVersion++;
            return;
        }
        if (index == SelectedIndex)
        {
            if (SelectMode) await ToggleItemSelection(index, shift);
            return;
        }
        SelectedIndex = index;
        if (SelectMode) await ToggleItemSelection(index, shift);
        else _lastSelectedIndex = index;
    }

    public void ItemDoubleClicked(int index, KeyModifiers modifiers)
    {
        var file = FileAt(index);
        if (file is null) return;
        bool media = file.FileType is 1 or 2 or 3;
        bool newWindow = modifiers.HasFlag(KeyModifiers.Shift) || modifiers.HasFlag(KeyModifiers.Control) || modifiers.HasFlag(KeyModifiers.Meta)
                         || (Settings.Settings.DblClickAction == "newWindow" && media);
        SelectedIndex = index;
        if (newWindow)
        {
            OpenViewerRequested?.Invoke(index);
            return;
        }
        if (!IsFilmstripView)
        {
            QuickViewVisible = true;
            QuickViewZoomFit = true;
        }
    }

    /// <summary>Open the separate image viewer window for a file index.</summary>
    public event Action<int>? OpenViewerRequested;

    async Task SelectRange(int anchor, int target)
    {
        int start = Math.Min(anchor, target), end = Math.Max(anchor, target);
        if (!await EnsureRangeLoaded(start, end))
        {
            Toast.Error(L.Get("info_panel.selection_load_failed"));
            return;
        }
        ClearSelectionFlags();
        SelectMode = true;
        QuickViewVisible = false;
        StopSlideShow();
        Settings.RightPanel.Show = false;
        for (int i = start; i <= end; i++) SetItemSelected(i, true);
        SelectedIndex = target;
        _lastSelectedIndex = target;
        SelectionVersion++;
    }

    /// <summary>Checkbox toggle (handleItemSelectToggled); shift extends from the last toggled item.</summary>
    public async Task ToggleItemSelection(int index, bool shift = false)
    {
        var target = FileAt(index);
        if (target is null) return;
        if (shift && _lastSelectedIndex != -1 && _lastSelectedIndex != index)
        {
            int start = Math.Min(_lastSelectedIndex, index), end = Math.Max(_lastSelectedIndex, index);
            bool state = !target.IsSelected;
            if (!await EnsureRangeLoaded(start, end))
            {
                Toast.Error(L.Get("info_panel.selection_load_failed"));
                return;
            }
            for (int i = start; i <= end; i++) SetItemSelected(i, state);
        }
        else
        {
            ApplySelection(target, !target.IsSelected);
        }
        SelectedIndex = index;
        _lastSelectedIndex = index;
        SelectionVersion++;
    }

    /// <summary>Shift+arrow extends the selection from the keyboard anchor.</summary>
    async Task<bool> ToggleKeyboardSelection(bool next)
    {
        if (QuickViewVisible) return false;
        int current = SelectedIndex;
        int target = next ? current + 1 : current - 1;
        if (current < 0 || target < 0 || target >= _files.Length) return false;
        if (_keyboardAnchor < 0) _keyboardAnchor = current;
        if (!SelectMode) SetSelectMode(true);
        int start = Math.Min(_keyboardAnchor, target), end = Math.Max(_keyboardAnchor, target);
        if (!await EnsureRangeLoaded(start, end))
        {
            Toast.Error(L.Get("info_panel.selection_load_failed"));
            return true;
        }
        for (int i = start; i <= end; i++) SetItemSelected(i, true);
        SelectedIndex = target;
        _lastSelectedIndex = target;
        SelectionVersion++;
        return true;
    }

    /// <summary>Select or clear a whole group (header checkbox).</summary>
    public async Task ToggleGroupSelection(GridRow group, bool selected)
    {
        List<FileId> ids;
        if (!_groupFileIds.TryGetValue(group.GroupId, out var cached))
        {
            try
            {
                var query = _query;
                ids = _query.Source == QuerySource.Search
                    ? _fileGroup.Where(kv => kv.Value == group.GroupId).Select(kv => kv.Key).ToList()
                    : await Task.Run(() => query.GroupFileIds(group.GroupId));
                _groupFileIds[group.GroupId] = ids;
            }
            catch
            {
                Toast.Error(L.Get("info_panel.selection_load_failed"));
                return;
            }
        }
        else ids = cached;

        Settings.RightPanel.Show = false;
        SelectMode = true;
        var idSet = ids.ToHashSet();
        long current = _groupSelectedCounts.GetValueOrDefault(group.GroupId);
        foreach (var id in idSet)
        {
            if (selected) _selectedIds.Add(id);
            else _selectedIds.Remove(id);
        }
        foreach (var item in _files) if (item is not null && idSet.Contains(item.Id)) item.IsSelected = selected;
        long next = selected ? group.Count : 0;
        _groupSelectedCounts[group.GroupId] = next;
        SelectedCount = _selectedIds.Count;
        long groupSize = _groupMeta.TryGetValue(group.GroupId, out var meta) ? meta.Size : 0;
        SelectedSize = Math.Max(0, SelectedSize + (selected ? groupSize : -groupSize) * (next != current ? 1 : 0));
        SelectionVersion++;
    }

    public async Task SelectAll()
    {
        var query = _query;
        bool hasUnloaded = _files.Any(f => f is null);
        _selectedIds.Clear();
        if (hasUnloaded || IsGrouped)
        {
            List<FileId> ids;
            try { ids = await Task.Run(query.FileIds); }
            catch
            {
                Toast.Error(L.Get("info_panel.selection_load_failed"));
                return;
            }
            _selectedIds.UnionWith(ids);
        }
        foreach (var item in _files)
        {
            if (item is null) continue;
            item.IsSelected = true;
            _selectedIds.Add(item.Id);
        }
        _groupSelectedCounts.Clear();
        foreach (var (groupId, meta) in _groupMeta) _groupSelectedCounts[groupId] = meta.Count;
        SelectedCount = _selectedIds.Count;
        SelectedSize = SelectedCount == TotalCount ? TotalSize : _files.Where(f => f is { IsSelected: true }).Sum(f => f!.Size);
        SelectMode = true;
        SelectionVersion++;
    }

    public void SelectNone()
    {
        ClearSelectionFlags();
        SelectMode = true;
    }

    public async Task InvertSelection()
    {
        if (_files.Any(f => f is null)) await LoadAll();
        var previouslySelected = new HashSet<FileId>(_selectedIds);
        _selectedIds.Clear();
        _groupSelectedCounts.Clear();
        long count = 0, size = 0;
        foreach (var item in _files)
        {
            if (item is null) continue;
            bool selected = !previouslySelected.Contains(item.Id);
            item.IsSelected = selected;
            if (!selected) continue;
            _selectedIds.Add(item.Id);
            count++;
            size += item.Size;
            if (_fileGroup.TryGetValue(item.Id, out var group)) _groupSelectedCounts[group] = _groupSelectedCounts.GetValueOrDefault(group) + 1;
        }
        SelectedCount = count;
        SelectedSize = size;
        SelectMode = true;
        SelectionVersion++;
    }

    public void UnselectFile(FileId fileId)
    {
        var item = _files.FirstOrDefault(f => f?.Id == fileId);
        if (item is not null) ApplySelection(item, false);
        else if (_selectedIds.Remove(fileId)) SelectedCount = Math.Max(0, SelectedCount - 1);
        SelectionVersion++;
    }

    /// <summary>Keep selection consistent after files were removed from the list.</summary>
    void RebuildSelection(HashSet<FileId> stillSelected)
    {
        _selectedIds.Clear();
        long count = 0, size = 0;
        foreach (var item in _files)
        {
            if (item is null) continue;
            bool selected = stillSelected.Contains(item.Id);
            item.IsSelected = selected;
            if (!selected) continue;
            _selectedIds.Add(item.Id);
            count++;
            size += item.Size;
        }
        SelectedCount = count;
        SelectedSize = size;
        if (count == 0)
        {
            SelectMode = false;
            _lastSelectedIndex = -1;
            _keyboardAnchor = -1;
        }
        SelectionVersion++;
    }

    /// <summary>Remove files from the in-memory list (after move/delete) without re-querying.</summary>
    void RemoveFromList(ICollection<FileId> ids)
    {
        if (ids.Count == 0) return;
        var set = ids as ISet<FileId> ?? ids.ToHashSet();
        if (IsGrouped || _files.Any(f => f is null))
        {
            // Sparse or grouped lists are re-paged from the database.
            int keep = SelectedIndex;
            _pendingInitialIndex = keep;
            var remaining = new HashSet<FileId>(_selectedIds.Where(id => !set.Contains(id)));
            int requestId = BeginRequest();
            ClearRows();
            _selectedIds.UnionWith(remaining);
            if (_query.Source == QuerySource.Search)
            {
                var files = _query.SearchFiles.Where(f => f.Id is not { } id || !set.Contains(id)).ToList();
                ApplyInMemory(files, new ContentQuery { Source = QuerySource.Search, SearchFiles = files });
                IsLoading = false;
                ContentReady = true;
            }
            else
            {
                _ = LoadQuery(_query, requestId);
            }
            SelectedCount = _selectedIds.Count;
            if (SelectedCount == 0) SelectMode = false;
            return;
        }
        var stillSelected = new HashSet<FileId>(_selectedIds.Where(id => !set.Contains(id)));
        int index = SelectedIndex;
        var kept = _files.Where(f => f is not null && !set.Contains(f.Id)).ToArray();
        _files = kept;
        TotalCount = kept.Length;
        TotalSize = kept.Sum(f => f!.Size);
        if (_query.Source == QuerySource.Search)
            _query = new ContentQuery { Source = QuerySource.Search, SearchFiles = kept.Select(f => f!.File).ToList() };
        OnPropertyChanged(nameof(FileCount));
        RebuildSelection(stillSelected);
        RowsReset?.Invoke();
        SelectedIndex = kept.Length == 0 ? -1 : Math.Clamp(index, 0, kept.Length - 1);
        OnPropertyChanged(nameof(SelectedFile));
        SelectedFileChanged?.Invoke(SelectedFile);
    }

    // ---------------------------------------------------------------------------------
    // Navigation, quick view and slideshow
    // ---------------------------------------------------------------------------------

    public void Navigate(bool next)
    {
        if (next && SelectedIndex < _files.Length - 1) SelectedIndex++;
        else if (!next && SelectedIndex > 0) SelectedIndex--;
        ScrollToFileRequested?.Invoke(SelectedIndex, false);
    }

    public void SelectIndex(int index, bool center = false)
    {
        if (index < 0 || index >= _files.Length) return;
        SelectedIndex = index;
        ScrollToFileRequested?.Invoke(index, center);
    }

    public void CloseQuickView()
    {
        QuickViewVisible = false;
        StopSlideShow();
    }

    DispatcherTimer? _slideTimer;

    public void ToggleSlideShow()
    {
        if (IsSlideShow) StopSlideShow();
        else
        {
            IsSlideShow = true;
            ScheduleNextSlide();
        }
    }

    public void StopSlideShow()
    {
        IsSlideShow = false;
        _slideTimer?.Stop();
    }

    void ScheduleNextSlide()
    {
        _slideTimer?.Stop();
        if (!IsSlideShow) return;
        // Videos advance when playback ends (SlideShowVideoEnded).
        if (SelectedFile?.IsVideo == true) return;
        var interval = TimeSpan.FromSeconds(Fmt.SlideShowIntervalSeconds(Settings.Settings.SlideShowInterval));
        _slideTimer ??= new DispatcherTimer(interval, DispatcherPriority.Normal, (_, _) =>
        {
            _slideTimer!.Stop();
            AdvanceSlideShow();
        });
        _slideTimer.Interval = interval;
        _slideTimer.Start();
    }

    void AdvanceSlideShow()
    {
        if (_files.Length == 0) return;
        SelectedIndex = SelectedIndex >= _files.Length - 1 ? 0 : SelectedIndex + 1;
        _ = EnsureFile(SelectedIndex);
        ScrollToFileRequested?.Invoke(SelectedIndex, false);
        ScheduleNextSlide();
    }

    public void SlideShowVideoEnded()
    {
        if (IsSlideShow) AdvanceSlideShow();
    }

    public void CycleViewBackground() => Settings.Settings.ViewBackground = (Settings.Settings.ViewBackground + 1) % 6;

    /// <summary>Whether a preview (quick view or filmstrip) is showing the current file.</summary>
    public string ActivePreviewMode => QuickViewVisible ? "quick-view" : IsFilmstripView ? "filmstrip" : "none";
}
