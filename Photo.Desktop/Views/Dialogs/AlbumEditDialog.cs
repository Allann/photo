using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.Views.Dialogs;

public sealed record AlbumEditResult(string FolderPath, string Name, string Description, bool IsNew, long FileTypes, long SmallImageFilter,
    List<string> ExcludedFolders, bool FiltersChanged);

/// <summary>Add / edit album (AlbumEdit.vue): general info, scan statistics and scan exclusions.</summary>
public sealed class AlbumEditDialog : ModalDialog
{
    static Loc L => Loc.Instance;

    /// <summary>Null while adding a new album.</summary>
    readonly AlbumId? _albumId;
    Album? _album;
    string _folder = "";
    readonly TextBox _name = new() { MaxLength = 255 };
    readonly TextBox _description = new() { MaxLength = 1024, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 56, MaxHeight = 200, VerticalContentAlignment = VerticalAlignment.Top };
    readonly TextBlock _folderText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
    readonly Button _selectFolder = new() { Classes = { "btn", "primary" } };
    readonly TextBlock _unavailable = new() { FontSize = 11, IsVisible = false };
    readonly Grid _generalGrid = new() { ColumnDefinitions = new ColumnDefinitions("90,*") };
    readonly StackPanel _scanRows = new() { Spacing = 4 };
    readonly Border _scanSection;
    readonly CheckBox _photos = new(), _raw = new(), _videos = new();
    readonly ComboBox _pixel = new() { MinWidth = 110 };
    readonly TextBox _folderSearch = new();
    readonly StackPanel _folderList = new() { Spacing = 2 };
    readonly TextBlock _foldersStatus = new() { FontSize = 12, Opacity = 0.5 };
    readonly TextBlock _typesRequired = new() { FontSize = 12, IsVisible = false };
    readonly TextBlock _previewFiles = new() { FontSize = 12 }, _previewExcluded = new() { FontSize = 12 };
    readonly Border _previewSection;
    readonly Button _ok;
    readonly Button _generalTab, _exclusionsTab;
    readonly Control _generalPanel, _exclusionsPanel;
    readonly HashSet<string> _excluded = new(StringComparer.Ordinal);
    List<string> _subfolders = [];
    string _initialFilters = "";
    int _previewRequest;
    readonly Dictionary<string, long[]> _previewCache = new();
    DispatcherTimer? _previewTimer;
    IDisposable? _progressSub, _finishedSub;
    IndexProgressPayload? _progress;

    public AlbumEditDialog(AlbumId? albumId, string initialFolder)
    {
        _albumId = albumId;
        bool isNew = albumId is null;
        Title = L.Get(isNew ? "album.edit.title_add" : "album.edit.title");
        Width = 460;

        // Tabs.
        _generalTab = TabButton(L.Get("album.edit.tab_general"));
        _exclusionsTab = TabButton(L.Get("album.edit.tab_exclusions"));
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 0, 0, 8) };
        tabs.Children.Add(_generalTab);
        tabs.Children.Add(_exclusionsTab);

        // General section.
        _selectFolder.Content = L.Get("album.edit.select_folder");
        _selectFolder.Click += async (_, _) => await PickFolder();
        _unavailable.Text = L.Get("album.folder_unavailable.title");
        _unavailable.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("WarningBrush"));
        var folderCell = new StackPanel { Spacing = 2 };
        var folderRow = new DockPanel();
        var changeFolder = new IconButton { Icon = "folder-plus", Size = IconButtonSize.Small, IsSelected = true, IsVisible = isNew };
        changeFolder.Click += async (_, _) => await PickFolder();
        DockPanel.SetDock(changeFolder, Dock.Right);
        folderRow.Children.Add(changeFolder);
        folderRow.Children.Add(_folderText);
        folderCell.Children.Add(folderRow);
        folderCell.Children.Add(_selectFolder);
        folderCell.Children.Add(_unavailable);
        _description.PlaceholderText = L.Get("album.edit.description_placeholder");
        AddRow(_generalGrid, L.Get("album.edit.folder"), folderCell);
        AddRow(_generalGrid, L.Get("album.edit.name"), _name);
        AddRow(_generalGrid, L.Get("album.edit.description"), _description);
        _name.TextChanged += (_, _) => UpdateOk();
        _scanSection = Section(L.Get("album.edit.section_scan"), _scanRows);
        var general = new StackPanel { Spacing = 8 };
        general.Children.Add(Section(L.Get("album.edit.section_general"), _generalGrid));
        general.Children.Add(_scanSection);
        _generalPanel = general;

        // Exclusions section.
        var typeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        foreach (var (box, key) in new[] { (_photos, "album.edit.photos"), (_raw, "album.edit.raw"), (_videos, "album.edit.videos") })
        {
            box.Content = L.Get(key);
            box.FontSize = 12;
            box.IsCheckedChanged += (_, _) => FiltersEdited();
            typeRow.Children.Add(box);
        }
        _typesRequired.Text = L.Get("album.edit.file_types_required");
        _typesRequired.Classes.Add("error");
        var typesBody = new StackPanel { Spacing = 6 };
        typesBody.Children.Add(Hint(L.Get("album.edit.file_types_hint")));
        typesBody.Children.Add(typeRow);
        typesBody.Children.Add(_typesRequired);

        _pixel.ItemsSource = new[] { L.Get("album.edit.filter_off"), "160 px", "320 px", "640 px" };
        _pixel.SelectedIndex = 0;
        _pixel.SelectionChanged += (_, _) => FiltersEdited();
        var pixelRow = new DockPanel();
        DockPanel.SetDock(_pixel, Dock.Right);
        pixelRow.Children.Add(_pixel);
        pixelRow.Children.Add(Hint(L.Get("album.edit.pixel_hint")));

        _folderSearch.PlaceholderText = L.Get("album.edit.search_folders");
        _folderSearch.TextChanged += (_, _) => RenderFolders();
        var folderScroll = new ScrollViewer { MaxHeight = 160, Content = _folderList };
        var foldersBody = new StackPanel { Spacing = 6 };
        foldersBody.Children.Add(Hint(L.Get("album.edit.excluded_hint")));
        foldersBody.Children.Add(_folderSearch);
        foldersBody.Children.Add(_foldersStatus);
        foldersBody.Children.Add(folderScroll);

        var exclusions = new StackPanel { Spacing = 8 };
        exclusions.Children.Add(Section(L.Get("album.edit.file_types"), typesBody));
        exclusions.Children.Add(Section(L.Get("album.edit.pixel_filter"), pixelRow));
        exclusions.Children.Add(Section(L.Get("album.edit.excluded_folders"), foldersBody));
        var previewGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("110,*") };
        AddRow(previewGrid, L.Get("album.edit.files_to_scan"), _previewFiles);
        AddRow(previewGrid, L.Get("album.edit.excluded_files"), _previewExcluded);
        _previewSection = Section(L.Get("album.edit.section_scan_preview"), previewGrid);
        exclusions.Children.Add(_previewSection);
        _exclusionsPanel = new ScrollViewer { MaxHeight = 480, Content = exclusions, IsVisible = false };

        // Buttons.
        var cancel = new Button { Content = L.Get("msgbox.cancel"), Classes = { "btn" } };
        cancel.Click += (_, _) => Cancel();
        _ok = new Button { Content = L.Get("msgbox.ok"), Classes = { "btn", "primary" } };
        _ok.Click += async (_, _) => await Confirm();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(_ok);

        var root = new StackPanel();
        root.Children.Add(tabs);
        root.Children.Add(_generalPanel);
        root.Children.Add(_exclusionsPanel);
        root.Children.Add(buttons);
        Body = root;

        _generalTab.Click += (_, _) => ShowTab(false);
        _exclusionsTab.Click += (_, _) => ShowTab(true);
        ShowTab(false);

        _progressSub = AppEvents.On<IndexProgressPayload>("index_progress", p =>
        {
            if (p.AlbumId != _albumId) return;
            _progress = p;
            RenderScan();
        });
        _finishedSub = AppEvents.On<IndexFinishedPayload>("index_finished", p =>
        {
            if (_albumId is not { } albumId || p.AlbumId != albumId) return;
            _ = Task.Run(() => Album.GetAlbumById(albumId)).ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully) Dispatcher.UIThread.Post(() =>
                {
                    _album = t.Result;
                    _progress = null;
                    _previewCache.Clear();
                    RenderScan();
                });
            });
        });
        Closed += _ =>
        {
            _progressSub?.Dispose();
            _finishedSub?.Dispose();
            _previewTimer?.Stop();
        };
        _ = Init(initialFolder);
    }

    Button TabButton(string text)
    {
        var b = new Button { Content = text, Background = Brushes.Transparent, Padding = new Thickness(0, 4), FontSize = 12, FontWeight = FontWeight.Bold, BorderThickness = new Thickness(0) };
        return b;
    }

    void ShowTab(bool exclusions)
    {
        _generalPanel.IsVisible = !exclusions;
        _exclusionsPanel.IsVisible = exclusions;
        _generalTab.Opacity = exclusions ? 0.45 : 1;
        _exclusionsTab.Opacity = exclusions ? 1 : 0.45;
    }

    static TextBlock Hint(string text) => new() { Text = text, FontSize = 12, Opacity = 0.45, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

    Border Section(string title, Control body)
    {
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(new TextBlock { Text = title.ToUpperInvariant(), FontSize = 10, FontWeight = FontWeight.Bold, LetterSpacing = 1.2, Opacity = 0.4 });
        stack.Children.Add(body);
        var border = new Border { Padding = new Thickness(8), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = stack };
        border.Bind(Border.BackgroundProperty, border.GetResourceObservable("Base300_30Brush"));
        border.Bind(Border.BorderBrushProperty, border.GetResourceObservable("BaseContent5Brush"));
        return border;
    }

    static void AddRow(Grid grid, string label, Control value)
    {
        int row = grid.RowDefinitions.Count;
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var l = new TextBlock { Text = label, FontSize = 11, Opacity = 0.45, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4) };
        Grid.SetRow(l, row);
        Grid.SetRow(value, row);
        Grid.SetColumn(value, 1);
        value.Margin = new Thickness(0, 3);
        grid.Children.Add(l);
        grid.Children.Add(value);
    }

    bool IsNew => _albumId is null;

    async Task Init(string initialFolder)
    {
        if (IsNew)
        {
            await SetFolder(initialFolder);
        }
        else if (_albumId is { } albumId)
        {
            _album = await Task.Run(() => { try { return LibraryOperations.GetAlbum(albumId); } catch { return null; } });
            if (_album is null) return;
            _name.Text = _album.Name;
            _description.Text = _album.Description ?? "";
            _photos.IsChecked = (_album.FileTypes & 1) == 0;
            _raw.IsChecked = (_album.FileTypes & 4) == 0;
            _videos.IsChecked = (_album.FileTypes & 2) == 0;
            _pixel.SelectedIndex = _album.SmallImageFilter switch { 160 => 1, 320 => 2, 640 => 3, _ => 0 };
            foreach (var f in _album.ExcludedFolders) _excluded.Add(f);
            _initialFilters = FilterKey();
            _unavailable.IsVisible = !_album.IsAccessible;
            AddRow(_generalGrid, L.Get("album.edit.created_at"), Value(Fmt.Timestamp(_album.CreatedAt, L.Get("format.date_time"))));
            AddRow(_generalGrid, L.Get("album.edit.modified_at"), Value(Fmt.Timestamp(_album.ModifiedAt, L.Get("format.date_time"))));
            await SetFolder(_album.Path);
        }
        _name.Focus();
    }

    static TextBlock Value(string text) => new() { Text = text, FontSize = 12, Opacity = 0.7 };

    async Task PickFolder()
    {
        var path = await Services.Dialogs.PickFolder(L.Get("album.edit.select_folder"));
        if (path is not null) await SetFolder(path);
    }

    async Task SetFolder(string path)
    {
        _folder = path;
        _folderText.Text = path;
        _folderText.IsVisible = path.Length > 0;
        _selectFolder.IsVisible = path.Length == 0;
        _name.IsEnabled = _description.IsEnabled = path.Length > 0;
        _scanSection.IsVisible = path.Length > 0;
        _previewSection.IsVisible = path.Length > 0;
        UpdateOk();
        if (path.Length == 0) return;
        if (IsNew)
        {
            _name.Text = Fmt.FolderName(path);
            _excluded.Clear();
        }
        _foldersStatus.Text = L.Get("album.edit.loading_folders");
        _foldersStatus.IsVisible = true;
        SchedulePreview(reset: true);
        try
        {
            _subfolders = await Task.Run(() => LibraryOperations.ListSubfolderNames(path));
            _foldersStatus.IsVisible = false;
        }
        catch
        {
            _subfolders = [];
            _foldersStatus.Text = L.Get("album.edit.folders_unavailable");
        }
        if (_subfolders.Count == 0 && _foldersStatus.IsVisible == false)
        {
            _foldersStatus.Text = L.Get("album.edit.no_subfolders");
            _foldersStatus.IsVisible = true;
        }
        _folderSearch.IsVisible = _subfolders.Count + _excluded.Count > 8;
        RenderFolders();
        RenderScan();
    }

    void RenderFolders()
    {
        _folderList.Children.Clear();
        var query = (_folderSearch.Text ?? "").ToLowerInvariant();
        foreach (var folder in _subfolders.Concat(_excluded).Distinct().OrderBy(f => f, StringComparer.CurrentCulture))
        {
            if (query.Length > 0 && !folder.ToLowerInvariant().Contains(query)) continue;
            var box = new CheckBox { IsChecked = _excluded.Contains(folder), FontSize = 12 };
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            content.Children.Add(new Icon { Kind = "folder", Width = 16, Height = 16 });
            content.Children.Add(new TextBlock { Text = folder, TextWrapping = TextWrapping.Wrap });
            box.Content = content;
            var name = folder;
            box.IsCheckedChanged += (_, _) =>
            {
                if (box.IsChecked == true) _excluded.Add(name); else _excluded.Remove(name);
                FiltersEdited();
            };
            _folderList.Children.Add(box);
        }
    }

    long FileTypes => 7 & ~((_photos.IsChecked == true ? 1 : 0) | (_videos.IsChecked == true ? 2 : 0) | (_raw.IsChecked == true ? 4 : 0));
    long SmallImageFilter => _pixel.SelectedIndex switch { 1 => 160, 2 => 320, 3 => 640, _ => 0 };
    List<string> ExcludedFolders => _excluded.OrderBy(f => f, StringComparer.Ordinal).ToList();
    string FilterKey() => $"{FileTypes}|{SmallImageFilter}|{string.Join("\u0001", ExcludedFolders)}";
    bool FiltersChanged => !IsNew && FilterKey() != _initialFilters;

    void FiltersEdited()
    {
        _typesRequired.IsVisible = FileTypes == 0;
        UpdateOk();
        SchedulePreview();
    }

    void UpdateOk()
    {
        _ok.IsEnabled = (_name.Text ?? "").Trim().Length > 0 && _folder.Length > 0 && FileTypes != 0;
        _ok.Content = FiltersChanged ? L.Get("album.edit.save_update") : L.Get("msgbox.ok");
    }

    void SchedulePreview(bool reset = false)
    {
        _previewRequest++;
        if (reset)
        {
            _previewFiles.Text = L.Get("album.edit.files_counting");
            _previewExcluded.Text = L.Get("album.edit.files_counting");
        }
        _previewTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(300), DispatcherPriority.Background, async (_, _) =>
        {
            _previewTimer!.Stop();
            await RefreshPreview();
        });
        _previewTimer.Stop();
        _previewTimer.Start();
    }

    async Task<long[]?> Count(string path, long fileTypes, long small, List<string> excluded)
    {
        var key = $"{path}|{fileTypes}|{small}|{string.Join("\u0001", excluded)}";
        if (_previewCache.TryGetValue(key, out var cached)) return cached;
        var result = await Task.Run(() =>
        {
            try
            {
                if (!Utils.DirectoryAccessible(path)) return null;
                var c = Utils.CountFolderFilesFiltered(path, fileTypes, excluded, small);
                return new[] { c.Folders, c.Images, c.ImageSize, c.Videos, c.VideoSize, c.ScanFiles, c.ScanSize };
            }
            catch { return null; }
        });
        if (result is not null) _previewCache[key] = result;
        return result;
    }

    long[]? _savedCounts;

    async Task RefreshPreview()
    {
        int request = _previewRequest;
        var path = _folder;
        if (path.Length == 0) return;
        if (!IsNew && _savedCounts is null && _album is not null)
            _savedCounts = await Count(path, _album.FileTypes, _album.SmallImageFilter, _album.ExcludedFolders);
        var result = await Count(path, FileTypes, SmallImageFilter, ExcludedFolders);
        var baseline = result is null ? null : await Count(path, 7, 0, []);
        if (request != _previewRequest) return;
        if (result is null || baseline is null)
        {
            _previewFiles.Text = _previewExcluded.Text = L.Get("album.edit.preview_unavailable");
            return;
        }
        _previewFiles.Text = FilesCount(result[5], result[6]);
        _previewExcluded.Text = FilesCount(Math.Max(0, baseline[5] - result[5]), Math.Max(0, baseline[6] - result[6]));
        _newPreview = (result[5], result[6]);
        RenderScan();
    }

    (long Count, long Size)? _newPreview;

    static string FilesCount(long count, long size) =>
        size > 0 || count == 0
            ? L.T("album.edit.files_count", ("count", Fmt.Number(count)), ("size", Fmt.FileSize(size)))
            : L.T("album.edit.files_count_without_size", ("count", Fmt.Number(count)));

    void RenderScan()
    {
        _scanRows.Children.Clear();
        void Row(string label, string value, bool error = false)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("110,*") };
            var l = new TextBlock { Text = label, FontSize = 11, Opacity = 0.45 };
            var v = new TextBlock { Text = value, FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap };
            if (error)
            {
                l.Classes.Add("error");
                v.Classes.Add("error");
            }
            Grid.SetColumn(v, 1);
            grid.Children.Add(l);
            grid.Children.Add(v);
            _scanRows.Children.Add(grid);
        }
        if (IsNew)
        {
            Row(L.Get("album.edit.files_to_scan"), _newPreview is { } p ? FilesCount(p.Count, p.Size) : L.Get("album.edit.files_counting"));
            return;
        }
        if (_album is null) return;
        bool scanning = _albumId is { } albumId && IndexingService.Instance.GetState(albumId) == AlbumScanState.Scanning && _progress is not null;
        if (scanning)
        {
            var p = _progress!;
            Row(L.Get("album.edit.scanning"), L.T("album.edit.scanning_files", ("current", Fmt.Number(p.Discovered + p.Skipped)),
                ("total", Fmt.Number(p.ScanTotal)), ("size", Fmt.FileSize(p.ScanTotalSize))));
            if (p.Discovered - p.Failed > 0) Row(L.Get("album.edit.indexed_files"), FilesCount(p.Discovered - p.Failed, Math.Max(0, p.CurrentSize - p.SkippedSize - p.FailedSize)));
            if (p.Skipped > 0) Row(L.Get("album.edit.skipped_files"), FilesCount(p.Skipped, p.SkippedSize));
            if (p.Failed > 0) Row(L.Get("album.edit.failed_files"), FilesCount(p.Failed, p.FailedSize), true);
            return;
        }
        long total = _album.Total ?? 0, merged = _album.MergedCount ?? 0, skipped = _album.SkippedCount ?? 0, failed = _album.FailedCount ?? 0;
        long indexedSize = _savedCounts is { } s ? s[2] + s[4] : 0;
        Row(L.Get("album.edit.scanned_files"), FilesCount(total + merged + skipped + failed, indexedSize + (_album.SkippedSize ?? 0)));
        if (total > 0) Row(L.Get("album.edit.indexed_files"), FilesCount(total, Math.Max(0, indexedSize - (_album.MergedSize ?? 0) - (_album.FailedSize ?? 0))));
        if (skipped > 0) Row(L.Get("album.edit.skipped_files"), FilesCount(skipped, _album.SkippedSize ?? 0));
        if (merged > 0) Row(L.Get("album.edit.merged_files"), FilesCount(merged, _album.MergedSize ?? 0));
        if (failed > 0) Row(L.Get("album.edit.failed_files"), FilesCount(failed, _album.FailedSize ?? 0), true);
        Row(L.Get("album.edit.last_scan_time"), Fmt.Timestamp(_album.LastScanTime?.At, L.Get("format.date_time")));
    }

    async Task Confirm()
    {
        if (!_ok.IsEnabled) return;
        var name = (_name.Text ?? "").Trim();
        if (IsNew)
        {
            var albums = await Task.Run(() => { try { return Album.GetAllAlbums(); } catch { return []; } });
            if (albums.Any(a => a.Path == _folder))
            {
                Toast.Warning(L.Get("tooltip.album_exists"));
                return;
            }
            if (albums.Any(a => Fmt.IsWithinRootPath(_folder, a.Path) || Fmt.IsWithinRootPath(a.Path, _folder)))
            {
                Toast.Warning(L.Get("tooltip.album_nested"));
                return;
            }
        }
        Close(new AlbumEditResult(_folder, name, _description.Text ?? "", IsNew, FileTypes, SmallImageFilter, ExcludedFolders, FiltersChanged));
    }
}
