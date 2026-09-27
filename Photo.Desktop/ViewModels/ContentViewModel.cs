using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Models;
using Photo.Desktop.Services;

namespace Photo.Desktop.ViewModels;

/// <summary>
/// The main gallery (Content.vue): resolves the current sidebar selection to a query, pages file
/// metadata in on demand, tracks selection and drives the grid, previews and side panels.
/// </summary>
public sealed partial class ContentViewModel : ObservableObject
{
    public const int RandomSort = 7;
    public const int FileTypeImage = 1, FileTypeVideo = 2, FileTypeRaw = 4;

    public UiSettings Settings { get; } = UiSettings.Instance;
    static LibrarySession Session => LibrarySession.Current;
    static LibraryState State => LibrarySession.Current.State;
    static Loc L => Loc.Instance;

    // ---- content data ----------------------------------------------------------------
    FileItem?[] _files = [];
    GridRow?[] _rows = [];
    ContentQuery _query = new();
    int _requestId;
    readonly HashSet<string> _pendingChunks = [];
    readonly Dictionary<string, (long Count, long Size)> _groupMeta = new();
    readonly Dictionary<string, List<FileId>> _groupFileIds = new();
    readonly Dictionary<FileId, string> _fileGroup = new();
    int _visibleFirst = -1, _visibleLast = -1;
    int _pendingInitialIndex = -1;

    public bool IsGrouped { get; private set; }
    public int FileCount => _files.Length;
    public int RowCount => IsGrouped ? _rows.Length : _files.Length;
    public ContentQuery Query => _query;
    public IReadOnlyList<ATimeLine> Timeline { get; private set; } = [];
    public IReadOnlyList<GroupedQueryGroup> Groups { get; private set; } = [];
    public List<(string Path, string Name)> FolderGroupRoots { get; } = [];

    /// <summary>The list changed shape (reload): the grid must drop its layout.</summary>
    public event Action? RowsReset;
    /// <summary>Loaded rows got metadata (aspect ratios may change).</summary>
    public event Action? RowsUpdated;
    /// <summary>Scroll the grid to a file index (center when true).</summary>
    public event Action<int, bool>? ScrollToFileRequested;

    [ObservableProperty] public partial string Title { get; set; } = "";
    [ObservableProperty] public partial string? TitleIcon { get; set; }
    [ObservableProperty] public partial bool IsLoading { get; set; }
    [ObservableProperty] public partial bool IsProcessing { get; set; }
    [ObservableProperty] public partial bool ContentReady { get; set; }
    [ObservableProperty] public partial long TotalCount { get; set; }
    [ObservableProperty] public partial long TotalSize { get; set; }
    [ObservableProperty] public partial int SelectedIndex { get; set; } = -1;
    [ObservableProperty] public partial bool IsCurrentFolderMissing { get; set; }
    [ObservableProperty] public partial bool IsCurrentFolderExcluded { get; set; }
    [ObservableProperty] public partial bool ImageSearchError { get; set; }
    [ObservableProperty] public partial bool ImageSearchLanguageUnsupported { get; set; }
    /// <summary>"none" | "similar" | "person" | "album" | "metadata" | "map".</summary>
    [ObservableProperty] public partial string TempViewMode { get; set; } = "none";
    [ObservableProperty] public partial bool LibraryEmpty { get; set; }
    [ObservableProperty] public partial bool IsContentActive { get; set; } = true;

    public ContentViewModel()
    {
        Nav.ContentChanged += force =>
        {
            // A different view keeps multi-select mode but starts with nothing selected.
            if (SelectMode) ClearSelectionFlags();
            ScheduleUpdate(force);
        };
        UiSettings.Changed += OnSettingsChanged;
        IndexingService.Instance.AlbumFinished += OnAlbumFinished;
        ThumbnailLoader.Instance.ThumbnailsInvalidated += OnThumbnailsInvalidated;
        AppEvents.On("refresh-content", _ => ScheduleUpdate(true));
        AppEvents.On("library-total-refreshed", _ =>
        {
            if (Settings.Main.SidebarIndex == Sidebar.Album) ScheduleUpdate(true, preserveIndex: true);
        });
        AppEvents.On("files-deleted", payload =>
        {
            if (payload is IReadOnlyCollection<FileId> ids) RemoveFilesFromList(ids);
        });
        try { _pendingInitialIndex = (int)AppConfig.Load().LastSelectedItemIndex; } catch { }
        InitSelection();
    }

    public FileItem? SelectedFile => SelectedIndex >= 0 && SelectedIndex < _files.Length ? _files[SelectedIndex] : null;

    public FileItem? FileAt(int index) => index >= 0 && index < _files.Length ? _files[index] : null;

    public GridRow? RowAt(int row) => IsGrouped && row >= 0 && row < _rows.Length ? _rows[row] : null;

    public bool IsGroupRow(int row) => IsGrouped && row >= 0 && row < _rows.Length && _rows[row] is { IsGroup: true };

    /// <summary>The file index shown at a grid row (-1 for headers and unloaded grouped rows).</summary>
    public int FileIndexOfRow(int row)
    {
        if (!IsGrouped) return row;
        return row >= 0 && row < _rows.Length && _rows[row] is { IsGroup: false } r ? r.FileIndex : -1;
    }

    readonly Dictionary<int, int> _fileToRow = new();

    public int RowOfFileIndex(int fileIndex) =>
        !IsGrouped ? fileIndex : _fileToRow.TryGetValue(fileIndex, out var row) ? row : -1;

    public double AspectRatioOfRow(int row)
    {
        int index = FileIndexOfRow(row);
        return index >= 0 && _files[index] is { } item ? item.AspectRatio : 1;
    }

    partial void OnSelectedIndexChanged(int value)
    {
        OnPropertyChanged(nameof(SelectedFile));
        var file = SelectedFile;
        if (value >= 0)
        {
            var index = value;
            _ = Task.Run(() =>
            {
                try
                {
                    var config = AppConfig.Load();
                    config.LastSelectedItemIndex = index;
                    AppConfig.Save(config);
                }
                catch { }
            });
        }
        SelectedFileChanged?.Invoke(file);
    }

    public event Action<FileItem?>? SelectedFileChanged;

    // ---------------------------------------------------------------------------------
    // Refresh scheduling
    // ---------------------------------------------------------------------------------

    DispatcherTimer? _updateTimer;
    bool _pendingForce;

    /// <summary>Coalesce bursts of selection changes into one query.</summary>
    public void ScheduleUpdate(bool force = false, bool preserveIndex = false)
    {
        _pendingForce |= force;
        if (preserveIndex && _pendingInitialIndex < 0) _pendingInitialIndex = SelectedIndex;
        _updateTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(30), DispatcherPriority.Background, (_, _) =>
        {
            _updateTimer!.Stop();
            var f = _pendingForce;
            _pendingForce = false;
            _ = UpdateContent(f);
        });
        _updateTimer.Stop();
        _updateTimer.Start();
    }

    void OnSettingsChanged(SettingsNode node, string? property)
    {
        Dispatcher.UIThread.Post(() =>
        {
            switch (node)
            {
                case SearchSettings when property is nameof(SearchSettings.FileType) or nameof(SearchSettings.SortType)
                    or nameof(SearchSettings.SortOrder) or nameof(SearchSettings.GroupBy):
                case GeneralSettings when property is nameof(GeneralSettings.ShowSubfolderFiles) or nameof(GeneralSettings.FolderSort)
                    or nameof(GeneralSettings.CalendarSort) or nameof(GeneralSettings.CategorySort) or nameof(GeneralSettings.Language):
                case CalendarSettings when property == nameof(CalendarSettings.View):
                case CameraSettings when property == nameof(CameraSettings.IsCamera):
                    ScheduleUpdate();
                    break;
                case GridSettings when property == nameof(GridSettings.ViewMode):
                    OnViewModeChanged();
                    break;
                case GeneralSettings when property == nameof(GeneralSettings.ThumbnailSize) || property == nameof(GeneralSettings.RawThumbnailSource):
                    ReloadThumbnails();
                    break;
            }
            OnPropertyChanged(nameof(GridSize));
            RaiseToolbar();
        });
    }

    // ---------------------------------------------------------------------------------
    // Loading
    // ---------------------------------------------------------------------------------

    void ClearRows()
    {
        _files = [];
        _rows = [];
        _fileToRow.Clear();
        IsGrouped = false;
        _groupMeta.Clear();
        _groupFileIds.Clear();
        _fileGroup.Clear();
        _pendingChunks.Clear();
        Groups = [];
        Timeline = [];
        TotalCount = 0;
        TotalSize = 0;
        ThumbnailLoader.Instance.ClearQueue();
        ResetGroupSelection();
        RowsReset?.Invoke();
        OnPropertyChanged(nameof(FileCount));
    }

    void ShowEmpty(int requestId)
    {
        if (requestId != _requestId) return;
        ClearRows();
        SelectedIndex = -1;
        IsLoading = false;
        ContentReady = true;
        OnPropertyChanged(nameof(EmptyMessage));
        OnPropertyChanged(nameof(EmptyHint));
    }

    static long CreateRandomSeed() => Random.Shared.NextInt64(1, 2_147_483_647);

    /// <summary>Load a query into the grid (getFileList / getSmartFileList / getCollectionFileList).</summary>
    async Task LoadQuery(ContentQuery query, int requestId)
    {
        _query = query;
        IsLoading = true;
        try
        {
            if (await TryLoadGrouped(requestId)) return;
            var (count, size) = await Task.Run(query.CountAndSum);
            if (requestId != _requestId) return;
            ApplyFlatResult(count, size);
            if (query.SupportsTimeline)
            {
                _ = Task.Run(query.TimeLine).ContinueWith(t =>
                {
                    if (t.IsCompletedSuccessfully)
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (requestId != _requestId) return;
                            Timeline = t.Result;
                            OnPropertyChanged(nameof(Timeline));
                        });
                });
            }
            Nav.PublishCount(count);
        }
        catch (Exception e)
        {
            Log.Error($"Content query failed: {e.Message}");
            if (requestId == _requestId) ClearRows();
        }
        finally
        {
            if (requestId == _requestId)
            {
                IsLoading = false;
                ContentReady = true;
                OnPropertyChanged(nameof(EmptyMessage));
                OnPropertyChanged(nameof(EmptyHint));
            }
        }
    }

    void ApplyFlatResult(long count, long size)
    {
        ResetSelectionForListUpdate();
        _files = new FileItem?[count];
        _rows = [];
        _fileToRow.Clear();
        IsGrouped = false;
        TotalCount = count;
        TotalSize = size;
        OnPropertyChanged(nameof(FileCount));
        RestoreInitialSelection();
        RowsReset?.Invoke();
    }

    /// <summary>Show an in-memory result list (search, similar images, map clusters).</summary>
    void ApplyInMemory(IReadOnlyList<AFile> files, ContentQuery query)
    {
        _query = query;
        ResetSelectionForListUpdate();
        _files = files.Select(f => (FileItem?)new FileItem(f)).ToArray();
        foreach (var item in _files) if (item is not null && _selectedIds.Contains(item.Id)) item.IsSelected = true;
        _rows = [];
        _fileToRow.Clear();
        IsGrouped = false;
        TotalCount = _files.Length;
        TotalSize = files.Sum(f => f.Size);
        OnPropertyChanged(nameof(FileCount));
        RestoreInitialSelection();
        if (SelectedIndex < 0 && _files.Length > 0) SelectedIndex = 0;
        RowsReset?.Invoke();
    }

    void RestoreInitialSelection()
    {
        if (_pendingInitialIndex >= 0 && _files.Length > 0)
        {
            SelectedIndex = Math.Min(_pendingInitialIndex, _files.Length - 1);
            _pendingInitialIndex = -1;
            var index = SelectedIndex;
            Dispatcher.UIThread.Post(() => ScrollToFileRequested?.Invoke(index, true), DispatcherPriority.Background);
        }
        else
        {
            SelectedIndex = _files.Length == 0 ? -1 : 0;
        }
    }

    // ---------------------------------------------------------------------------------
    // Grouping
    // ---------------------------------------------------------------------------------

    public bool IsRandomSort => EffectiveSortType == RandomSort;

    int EffectiveSortType => ActiveSmartAlbum is { } album ? (int)album.Sort.Type : Settings.Search.SortType;

    public int EffectiveGroupBy
    {
        get
        {
            if (IsRandomSort) return Services.GroupBy.None;
            if (Session.ActivePane != "collection" && Settings.Main.SidebarIndex == Sidebar.SmartAlbum && ActiveSmartAlbum is { } album)
                return (int)album.Group.Type;
            return Settings.Search.GroupBy;
        }
    }

    bool IsGroupingSupported() =>
        EffectiveGroupBy > 0 && !IsFilmstripView && TempViewMode == "none" && _query.Source != QuerySource.Search && !IsScanStreamingMode;

    async Task<bool> TryLoadGrouped(int requestId)
    {
        if (!IsGroupingSupported()) return false;
        if (EffectiveGroupBy == Services.GroupBy.Folder && FolderGroupRoots.Count == 0)
        {
            var albums = await Task.Run(() => { try { return Album.GetAllAlbums(); } catch { return []; } });
            FolderGroupRoots.Clear();
            FolderGroupRoots.AddRange(albums.Where(a => !string.IsNullOrEmpty(a.Path)).Select(a => (a.Path, a.Name)));
        }
        int chunk = Settings.Main.SelectionChunkSize;
        GroupedQueryResult result;
        try { result = await Task.Run(() => _query.GroupedRows(0, chunk)); }
        catch (Exception e)
        {
            Log.Error($"Grouped query failed: {e.Message}");
            return false;
        }
        if (requestId != _requestId) return true;

        ResetSelectionForListUpdate();
        IsGrouped = true;
        _files = new FileItem?[result.TotalItemCount];
        _rows = new GridRow?[result.TotalRowCount];
        _fileToRow.Clear();
        TotalCount = result.TotalItemCount;
        TotalSize = result.TotalSize;
        Groups = result.Groups;
        _groupMeta.Clear();
        foreach (var group in result.Groups)
        {
            if (group.RowIndex >= 0 && group.RowIndex < _rows.Length)
                _rows[group.RowIndex] = MakeGroupRow(group.GroupId, group.Label, group.Count, group.Size);
            _groupMeta[group.GroupId] = (group.Count, group.Size);
        }
        ApplyGroupedRows(result.Rows, 0);
        OnPropertyChanged(nameof(FileCount));
        RestoreInitialSelection();
        RowsReset?.Invoke();
        Nav.PublishCount(result.TotalItemCount);
        return true;
    }

    GridRow MakeGroupRow(string groupId, string label, long count, long size) => new()
    {
        IsGroup = true,
        GroupId = groupId,
        Label = FormatGroupLabel(label),
        Count = count,
        Size = size,
        Icon = GroupIcon(groupId),
    };

    List<FileItem> ApplyGroupedRows(List<GroupedQueryRow> rows, long offset)
    {
        var loaded = new List<FileItem>();
        for (int j = 0; j < rows.Count; j++)
        {
            long rowIndex = offset + j;
            if (rowIndex >= _rows.Length) continue;
            var row = rows[j];
            if (row.Type == "group")
            {
                _rows[rowIndex] = MakeGroupRow(row.GroupId, row.Label ?? "", row.Count ?? 0, row.Size ?? 0);
                _groupMeta[row.GroupId] = (row.Count ?? 0, row.Size ?? 0);
                continue;
            }
            int fileIndex = (int)(row.FileIndex ?? -1);
            _rows[rowIndex] = new GridRow { IsGroup = false, GroupId = row.GroupId, FileIndex = fileIndex };
            if (fileIndex < 0 || fileIndex >= _files.Length || row.File is null) continue;
            _fileToRow[fileIndex] = (int)rowIndex;
            var item = _files[fileIndex];
            if (item is null)
            {
                item = new FileItem(row.File);
                if (_selectedIds.Contains(item.Id)) item.IsSelected = true;
                _files[fileIndex] = item;
            }
            if (!string.IsNullOrEmpty(row.GroupId)) _fileGroup[item.Id] = row.GroupId;
            loaded.Add(item);
        }
        return loaded;
    }

    string? GroupIcon(string groupId) => EffectiveGroupBy switch
    {
        Services.GroupBy.Folder => "folder",
        Services.GroupBy.Day => "calendar-day",
        Services.GroupBy.Month or Services.GroupBy.Year => "calendar-month",
        Services.GroupBy.Rating => "star-filled",
        Services.GroupBy.Culling => groupId == "1" ? "flag-fill" : groupId == "2" ? "flag-off" : "flag",
        Services.GroupBy.FileType => groupId is "image" or "raw" ? "photo" : groupId == "video" ? "video" : "files",
        Services.GroupBy.Location => "map-pin",
        Services.GroupBy.Camera => "camera",
        Services.GroupBy.Lens => "camera-aperture",
        _ => "files",
    };

    string FormatGroupLabel(string label)
    {
        switch (label)
        {
            case "unknown-location": return L.Get("search.unknown_location");
            case "unknown-camera": return L.Get("search.unknown_camera");
            case "unknown-lens": return L.Get("search.unknown_lens");
        }
        int groupBy = EffectiveGroupBy;
        if (groupBy is Services.GroupBy.Day or Services.GroupBy.Month or Services.GroupBy.Year)
        {
            if (!long.TryParse(label, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ts)) return label;
            var dt = DateTimeOffset.FromUnixTimeSeconds(ts).LocalDateTime;
            if (groupBy == Services.GroupBy.Year && Settings.Main.SidebarIndex == Sidebar.Library && State.Library.Item == LibItem.Today)
                return Fmt.Date(dt.Year, DateTime.Today.Month, DateTime.Today.Day, L.Get("format.date_long"));
            return groupBy switch
            {
                Services.GroupBy.Day => Fmt.Date(dt.Year, dt.Month, dt.Day, L.Get("format.date_long")),
                Services.GroupBy.Month => Fmt.Date(dt.Year, dt.Month, 1, L.Get("format.month")),
                _ => Fmt.Date(dt.Year, 1, 1, L.Get("format.year")),
            };
        }
        if (groupBy == Services.GroupBy.Folder)
        {
            if (string.IsNullOrEmpty(label) || label == "Unknown folder") return label;
            var root = FolderGroupRoots.Where(r => Fmt.IsWithinRootPath(label, r.Path)).OrderByDescending(r => r.Path.Length).FirstOrDefault();
            return root.Path is null ? label : Fmt.FolderBreadcrumb(label, root.Path, root.Name);
        }
        if (groupBy == Services.GroupBy.Rating)
        {
            int rating = int.TryParse(label, out var r) ? r : 0;
            return rating <= 0 ? L.Get("rating.unrated") : L.Get(RatingKey(rating));
        }
        if (groupBy == Services.GroupBy.Culling)
        {
            return label switch { "1" => L.Get("culling.picks"), "2" => L.Get("culling.rejected"), _ => L.Get("culling.unreviewed") };
        }
        if (groupBy == Services.GroupBy.FileType)
        {
            var options = L.Array("toolbar.filter.file_type_options");
            return label switch
            {
                "image" => options.ElementAtOrDefault(1) ?? "Photos",
                "raw" => options.ElementAtOrDefault(2) ?? "RAW Files",
                "video" => options.ElementAtOrDefault(3) ?? "Videos",
                "other" => L.Get("toolbar.filter.file_type_other"),
                _ => label,
            };
        }
        return label;
    }

    public static string RatingKey(int rating) => rating switch
    {
        5 => "rating.five_stars",
        4 => "rating.four_stars",
        3 => "rating.three_stars",
        2 => "rating.two_stars",
        1 => "rating.one_star",
        _ => "rating.unrated",
    };

    // ---------------------------------------------------------------------------------
    // Paging
    // ---------------------------------------------------------------------------------

    int VisibleCount => _visibleLast >= _visibleFirst && _visibleFirst >= 0 ? _visibleLast - _visibleFirst + 1 : 64;

    /// <summary>The grid reports which rows are on screen (plus buffer).</summary>
    public void OnVisibleRangeChanged(int firstRow, int lastRow)
    {
        _visibleFirst = firstRow;
        _visibleLast = lastRow;
        if (lastRow < firstRow) return;
        ThumbnailLoader.Instance.ClearQueue();
        _ = LoadVisible(firstRow, lastRow);
    }

    async Task LoadVisible(int firstRow, int lastRow)
    {
        int requestId = _requestId;
        await FetchRows(firstRow, lastRow + 1);
        if (requestId != _requestId) return;
        RequestVisibleThumbnails();
        int buffer = Math.Clamp(VisibleCount, 40, 120);
        await FetchRows(lastRow + 1, lastRow + 1 + buffer);
        if (requestId != _requestId) return;
        await FetchRows(Math.Max(0, firstRow - buffer), firstRow);
    }

    void RequestVisibleThumbnails()
    {
        if (_visibleLast < _visibleFirst) return;
        var items = new List<FileItem>();
        for (int row = Math.Max(0, _visibleFirst); row <= _visibleLast && row < RowCount; row++)
        {
            int index = FileIndexOfRow(row);
            if (index >= 0 && _files[index] is { } item) items.Add(item);
        }
        // Selected file first so the preview/info panel get it quickly.
        if (SelectedFile is { } selected) items.Insert(0, selected);
        ThumbnailLoader.Instance.Request(items);
    }

    /// <summary>Load file metadata for grid rows [start, end).</summary>
    public async Task FetchRows(int start, int end)
    {
        if (IsGrouped)
        {
            await FetchGroupedRows(start, end);
            return;
        }
        await FetchFiles(start, end);
    }

    async Task FetchFiles(int start, int end)
    {
        int requestId = _requestId;
        start = Math.Max(0, start);
        end = Math.Min(_files.Length, end);
        if (start >= end || _query.Source == QuerySource.Search) return;
        int chunkSize = Math.Max(1, Math.Min(Settings.Main.SelectionChunkSize, Math.Max(32, VisibleCount)));
        var tasks = new List<Task>();
        for (int chunk = start / chunkSize; chunk <= (end - 1) / chunkSize; chunk++)
        {
            int chunkStart = chunk * chunkSize;
            int chunkEnd = Math.Min(_files.Length, chunkStart + chunkSize);
            bool needs = false;
            for (int i = chunkStart; i < chunkEnd; i++) if (_files[i] is null) { needs = true; break; }
            if (!needs) continue;
            var key = $"{requestId}:{chunkStart}:{chunkSize}";
            if (!_pendingChunks.Add(key)) continue;
            var query = _query;
            tasks.Add(Task.Run(() => query.Files(chunkStart, chunkSize)).ContinueWith(t =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _pendingChunks.Remove(key);
                    if (requestId != _requestId || !t.IsCompletedSuccessfully) return;
                    var files = t.Result;
                    for (int j = 0; j < files.Count; j++)
                    {
                        int index = chunkStart + j;
                        if (index >= _files.Length) break;
                        if (_files[index] is not null) continue;
                        var item = new FileItem(files[j]);
                        if (_selectedIds.Contains(item.Id)) item.IsSelected = true;
                        _files[index] = item;
                        if (index == SelectedIndex)
                        {
                            OnPropertyChanged(nameof(SelectedFile));
                            SelectedFileChanged?.Invoke(item);
                        }
                    }
                    RowsUpdated?.Invoke();
                });
            }));
        }
        if (tasks.Count > 0) await Task.WhenAll(tasks);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
    }

    async Task FetchGroupedRows(int start, int end)
    {
        int requestId = _requestId;
        start = Math.Max(0, start);
        end = Math.Min(_rows.Length, end);
        if (start >= end) return;
        int chunkSize = Math.Max(1, Settings.Main.SelectionChunkSize);
        var tasks = new List<Task>();
        for (int chunk = start / chunkSize; chunk <= (end - 1) / chunkSize; chunk++)
        {
            int chunkStart = chunk * chunkSize;
            int chunkEnd = Math.Min(_rows.Length, chunkStart + chunkSize);
            bool needs = false;
            for (int i = chunkStart; i < chunkEnd; i++)
                if (_rows[i] is null || (_rows[i] is { IsGroup: false } r && (r.FileIndex < 0 || _files[r.FileIndex] is null))) { needs = true; break; }
            if (!needs) continue;
            var key = $"{requestId}:g:{chunkStart}:{chunkSize}";
            if (!_pendingChunks.Add(key)) continue;
            var query = _query;
            tasks.Add(Task.Run(() => query.GroupedRows(chunkStart, chunkEnd - chunkStart)).ContinueWith(t =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _pendingChunks.Remove(key);
                    if (requestId != _requestId || !t.IsCompletedSuccessfully) return;
                    ApplyGroupedRows(t.Result.Rows, chunkStart);
                    if (SelectedFile is { } selected) SelectedFileChanged?.Invoke(selected);
                    RowsUpdated?.Invoke();
                });
            }));
        }
        if (tasks.Count > 0) await Task.WhenAll(tasks);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
    }

    /// <summary>Ensure the file at <paramref name="index"/> is loaded.</summary>
    public async Task<FileItem?> EnsureFile(int index)
    {
        if (index < 0 || index >= _files.Length) return null;
        if (_files[index] is { } loaded) return loaded;
        if (IsGrouped)
        {
            // Grouped rows are addressed by row; the row index is at most index + group count.
            int row = RowOfFileIndex(index);
            if (row < 0)
            {
                // File rows keep their order, so row >= index and at most one header per group precedes it.
                await FetchGroupedRows(index, Math.Min(_rows.Length, index + Groups.Count + 1));
            }
            else
            {
                await FetchGroupedRows(row, row + 1);
            }
        }
        else
        {
            await FetchFiles(index, index + 1);
        }
        return _files[index];
    }

    /// <summary>Load every file (for select-all style operations).</summary>
    public async Task<List<FileItem>> LoadAll()
    {
        if (_files.Length > 0 && _files.Any(f => f is null))
        {
            IsProcessing = true;
            try
            {
                int chunk = Math.Max(1, Settings.Main.SelectionChunkSize);
                if (IsGrouped) await FetchGroupedRows(0, _rows.Length);
                else
                {
                    for (int start = 0; start < _files.Length; start += chunk * 8)
                        await FetchFiles(start, Math.Min(_files.Length, start + chunk * 8));
                }
            }
            finally { IsProcessing = false; }
        }
        return _files.Where(f => f is not null).Cast<FileItem>().ToList();
    }

    void ReloadThumbnails()
    {
        foreach (var item in _files)
        {
            if (item is null) continue;
            item.Thumbnail = null;
            item.ThumbState = ThumbState.None;
        }
        RequestVisibleThumbnails();
    }

    void OnThumbnailsInvalidated(IReadOnlyList<FileId> ids)
    {
        var set = ids.ToHashSet();
        var changed = new List<FileItem>();
        foreach (var item in _files)
        {
            if (item is null || !set.Contains(item.Id)) continue;
            changed.Add(item);
        }
        if (changed.Count == 0) return;
        _ = Task.Run(() => changed.Select(i => (i, AFile.GetFileInfo(i.Id))).ToList()).ContinueWith(t =>
        {
            if (!t.IsCompletedSuccessfully) return;
            Dispatcher.UIThread.Post(() =>
            {
                foreach (var (item, file) in t.Result) if (file is not null) item.Update(file);
                ThumbnailLoader.Instance.Request(changed, force: false);
                FileContentChanged?.Invoke(changed);
            });
        });
    }

    /// <summary>Files whose on-disk content changed (previews should reload).</summary>
    public event Action<IReadOnlyList<FileItem>>? FileContentChanged;

    void OnAlbumFinished(AlbumId albumId)
    {
        if (Settings.Main.SidebarIndex == Sidebar.Album && State.Album.Id == albumId)
        {
            DispatcherTimer.RunOnce(() => ScheduleUpdate(true, preserveIndex: true), TimeSpan.FromMilliseconds(200));
        }
    }

    /// <summary>Remove files from the list after they were deleted elsewhere.</summary>
    public void RemoveFilesFromList(IReadOnlyCollection<FileId> ids)
    {
        if (ids.Count == 0 || _files.Length == 0) return;
        if (TempViewMode != "none" || IsGrouped || _query.Source != QuerySource.Search)
        {
            // Query-backed lists re-page cleanly from the database.
            ScheduleUpdate(true, preserveIndex: true);
            return;
        }
        var set = ids.ToHashSet();
        var kept = _files.Where(f => f is not null && !set.Contains(f.Id)).Select(f => f!.File).ToList();
        int index = SelectedIndex;
        ApplyInMemory(kept, new ContentQuery { Source = QuerySource.Search, SearchFiles = kept });
        SelectedIndex = kept.Count == 0 ? -1 : Math.Clamp(index, 0, kept.Count - 1);
    }

    // ---------------------------------------------------------------------------------
    // Empty state
    // ---------------------------------------------------------------------------------

    public string EmptyMessage
    {
        get
        {
            if (IsCurrentFolderMissing) return L.Get("album.folder_unavailable.title");
            if (ImageSearchError) return L.Get("tooltip.not_found.image_search_failed");
            if (ImageSearchLanguageUnsupported) return L.Get("tooltip.not_found.image_search_language_unsupported");
            var key = NormalizeFileTypeMask(Settings.Search.FileType) switch
            {
                FileTypeImage => "image_files",
                FileTypeVideo => "video_files",
                FileTypeRaw => "raw_files",
                FileTypeImage | FileTypeVideo => "image_video_files",
                FileTypeImage | FileTypeRaw => "image_raw_files",
                FileTypeVideo | FileTypeRaw => "raw_video_files",
                _ => "files",
            };
            return L.Has($"tooltip.not_found.{key}") ? L.Get($"tooltip.not_found.{key}") : L.Get("tooltip.not_found.files");
        }
    }

    public string EmptyHint
    {
        get
        {
            if (IsCurrentFolderMissing) return L.Get("album.folder_unavailable.description");
            if (ImageSearchError) return L.Get("tooltip.not_found.image_search_failed_hint");
            if (ImageSearchLanguageUnsupported) return L.Get("tooltip.not_found.image_search_language_unsupported_hint");
            if (!ShowFolderFiles) return "";
            if (IsCurrentFolderExcluded) return L.Get("tooltip.not_found.folder_excluded_hint");
            if (!Settings.Settings.ShowSubfolderFiles) return L.Get("tooltip.not_found.folder_files_hint");
            return "";
        }
    }

    public bool ShowFolderFiles => Settings.Main.SidebarIndex == Sidebar.Album && State.Album.Id is not null && !State.Album.Selected;

    public static int NormalizeFileTypeMask(int mask)
    {
        int m = mask & (FileTypeImage | FileTypeVideo | FileTypeRaw);
        return m == (FileTypeImage | FileTypeVideo | FileTypeRaw) ? 0 : m;
    }
}
