using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Models;
using Photo.Desktop.Services;
using Photo.Desktop.ViewModels;

namespace Photo.Desktop.Views;

/// <summary>The content pane (Content.vue): toolbar, gallery grid, previews, right panel and status bar.</summary>
public partial class ContentView : UserControl
{
    static Loc L => Loc.Instance;
    static UiSettings Settings => UiSettings.Instance;

    ContentViewModel? _vm;
    readonly GridCellContext _ctx = new();
    GallerySource? _source;
    string? _rightContent;
    string _previewKind = "";
    bool _mapStale;
    Control? _dragSplitter;
    Point _dragStart;
    double _dragStartWidth;

    /// <summary>Creates the right panel for "info" / "selection" / "dedup" (set by the app shell).</summary>
    public static Func<string, ContentViewModel, Control?>? RightPanelFactory { get; set; }
    /// <summary>Creates the media preview for "quick-view" / "filmstrip".</summary>
    public static Func<string, ContentViewModel, Control?>? PreviewFactory { get; set; }
    /// <summary>Creates the photo map view.</summary>
    public static Func<ContentViewModel, Control?>? MapFactory { get; set; }

    public ContentView()
    {
        InitializeComponent();
        WelcomeHost.Content = new WelcomeView();
        Gallery.VisibleRangeChanged += (first, last) => _vm?.OnVisibleRangeChanged(first, last);
        Gallery.PropertyChanged += OnGalleryPropertyChanged;
        GalleryScroll.ScrollRequested += offset => Gallery.Offset = offset;
        GalleryScroll.ItemSelected += row => _ = SelectTimelineRow(row);
        AddHandler(KeyDownEvent, OnContentKeyDown, RoutingStrategies.Bubble);
        AddHandler(KeyUpEvent, (_, e) => _vm?.OnKeyUp(e), RoutingStrategies.Bubble);
        AddHandler(PointerPressedEvent, (_, _) => ActivatePane(), RoutingStrategies.Tunnel);
        AddHandler(PointerWheelChangedEvent, OnContentWheel, RoutingStrategies.Tunnel);

        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => DropOverlay.IsVisible = false);
        AddHandler(DragDrop.DropEvent, OnDrop);

        Settings.Settings.Grid.PropertyChanged += (_, _) => ApplyGridSettings();
        Settings.Settings.PropertyChanged += (_, _) => ApplyGridSettings();
        Settings.RightPanel.PropertyChanged += (_, _) => UpdateRightPanel();
        Settings.Content.PropertyChanged += (_, _) => UpdateLayoutMode();
        IndexingService.Instance.PropertyChanged += (_, _) => UpdateScan();
        L.LanguageChanged += () =>
        {
            UpdateToolbarLabels();
            UpdateStatus();
            UpdateEmptyState();
        };
    }

    void ActivatePane()
    {
        if (LibrarySession.Current.ActivePane == "collection" && _vm is not null) { }
        if (_vm is not null) _vm.IsContentActive = true;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) Detach(_vm);
        _vm = DataContext as ContentViewModel;
        if (_vm is null) return;
        Attach(_vm);
    }

    void Attach(ContentViewModel vm)
    {
        _source = new GallerySource(this, vm, _ctx);
        Gallery.Source = _source;
        vm.PropertyChanged += OnVmChanged;
        vm.RowsReset += OnRowsReset;
        vm.RowsUpdated += OnRowsUpdated;
        vm.ScrollToFileRequested += OnScrollToFile;
        vm.ScrollRestoreRequested += OnScrollRestore;
        vm.FileMetaChanged += OnFileMetaChanged;
        vm.NextIndexByRow = NextIndexByRow;
        vm.DedupStatusesChanged += OnDedupStatuses;
        _ctx.DedupStatus = id => _vm?.DedupStatuses.GetValueOrDefault(id);
        vm.TagDialogRequested += OnTagDialog;
        vm.CollectionDialogRequested += OnCollectionDialog;
        vm.MoveToDialogRequested += OnMoveToDialog;
        vm.OpenViewerRequested += OnOpenViewer;
        vm.CompareRequested += OnCompare;
        vm.ManageExternalAppsRequested += OnManageExternalApps;
        vm.PrintRequested += OnPrint;
        vm.EditRequested += OnEdit;
        ApplyGridSettings();
        UpdateLayoutMode();
        UpdateRightPanel();
        UpdateToolbarLabels();
        UpdateBreadcrumb();
        UpdateStatus();
        UpdateScan();
        UpdateEmptyState();
    }

    void Detach(ContentViewModel vm)
    {
        vm.PropertyChanged -= OnVmChanged;
        vm.RowsReset -= OnRowsReset;
        vm.RowsUpdated -= OnRowsUpdated;
        vm.ScrollToFileRequested -= OnScrollToFile;
        vm.ScrollRestoreRequested -= OnScrollRestore;
        vm.FileMetaChanged -= OnFileMetaChanged;
        vm.NextIndexByRow = null;
        vm.DedupStatusesChanged -= OnDedupStatuses;
        vm.TagDialogRequested -= OnTagDialog;
        vm.CollectionDialogRequested -= OnCollectionDialog;
        vm.MoveToDialogRequested -= OnMoveToDialog;
        vm.OpenViewerRequested -= OnOpenViewer;
        vm.CompareRequested -= OnCompare;
        vm.ManageExternalAppsRequested -= OnManageExternalApps;
        vm.PrintRequested -= OnPrint;
        vm.EditRequested -= OnEdit;
    }

    static void OnManageExternalApps() => _ = Services.Dialogs.Show(new Dialogs.ExternalAppsDialog());

    void OnEdit(int index)
    {
        if (_vm?.FileAt(index) is not { IsImage: true } file || TopLevel.GetTopLevel(this) is not Window owner) return;
        ImageEditorWindow.Open(owner, _vm, file);
    }

    /// <summary>Print through the OS handler for the file (the web app printed via the browser).</summary>
    void OnPrint(int index)
    {
        if (_vm?.FileAt(index)?.FilePath is not { } path) return;
        try
        {
            System.Diagnostics.ProcessStartInfo info;
            if (OperatingSystem.IsWindows()) info = new System.Diagnostics.ProcessStartInfo(path) { Verb = "print", UseShellExecute = true };
            else if (OperatingSystem.IsMacOS()) info = new System.Diagnostics.ProcessStartInfo("lpr", [path]);
            else info = new System.Diagnostics.ProcessStartInfo("lp", [path]);
            System.Diagnostics.Process.Start(info);
        }
        catch (Exception e)
        {
            Log.Error($"Print failed: {e.Message}");
            Toast.Error(e.Message);
        }
    }

    void OnOpenViewer(int index)
    {
        if (_vm is null || TopLevel.GetTopLevel(this) is not Window owner) return;
        if (index >= 0) _vm.SelectedIndex = index;
        ImageViewerWindow.OpenSingle(owner, _vm);
    }

    void OnCompare(IReadOnlyList<FileItem> files)
    {
        if (_vm is null || TopLevel.GetTopLevel(this) is not Window owner) return;
        ImageViewerWindow.OpenCompare(owner, _vm, files);
    }

    async Task OnTagDialog(IReadOnlyList<FileId> fileIds)
    {
        var dialog = new Dialogs.TaggingDialog(fileIds);
        dialog.StatesChanged += states => _vm?.OnTagStates(states);
        if (await Services.Dialogs.Show(dialog) is List<ATagFileState> states) _vm?.OnTagStates(states);
    }

    async Task OnCollectionDialog(IReadOnlyList<FileId> fileIds)
    {
        var dialog = new Dialogs.AddToCollectionDialog(fileIds);
        dialog.CollectionDeleted += id => _vm?.OnCollectionDeleted(id);
        if (await Services.Dialogs.Show(dialog) is Dialogs.CollectionsApplied result && _vm is not null) await _vm.OnCollectionsApplied(result);
    }

    static async Task<(AlbumId AlbumId, FolderId? FolderId, string FolderPath)?> OnMoveToDialog(string title)
    {
        var dialog = new Dialogs.MoveToDialog(title, L.Get("msgbox.move_to.ok"));
        return await Services.Dialogs.Show(dialog) is Dialogs.MoveToResult r ? (r.AlbumId, r.FolderId, r.FolderPath) : null;
    }

    // ---------------------------------------------------------------------------------
    // View model changes
    // ---------------------------------------------------------------------------------

    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm is null) return;
        switch (e.PropertyName)
        {
            case nameof(ContentViewModel.SelectedIndex):
                _ctx.ActiveIndex = _vm.SelectedIndex;
                Gallery.RefreshVisible();
                UpdateStatus();
                UpdatePreview();
                UpdateNavButtons();
                UpdateScrollBar();
                break;
            case nameof(ContentViewModel.SelectMode):
            case nameof(ContentViewModel.SelectionVersion):
                _ctx.SelectMode = _vm.SelectMode;
                Gallery.RefreshVisible();
                UpdateRightPanel();
                break;
            case nameof(ContentViewModel.RightPanelContent):
            case nameof(ContentViewModel.IsInfoPanelOpen):
                UpdateRightPanel();
                break;
            case nameof(ContentViewModel.IsFilmstripView):
            case nameof(ContentViewModel.IsMapView):
            case nameof(ContentViewModel.IsFilmstripVertical):
            case nameof(ContentViewModel.QuickViewVisible):
                UpdateLayoutMode();
                break;
            case nameof(ContentViewModel.GridSize):
                ApplyGridSettings();
                break;
            case nameof(ContentViewModel.Title):
                UpdateBreadcrumb();
                break;
            case nameof(ContentViewModel.TempViewMode):
                UpdateBreadcrumb();
                UpdateLayoutMode();
                break;
            case nameof(ContentViewModel.TotalCount):
            case nameof(ContentViewModel.TotalSize):
            case nameof(ContentViewModel.FileCount):
                UpdateStatus();
                UpdateEmptyState();
                UpdateScrollBar();
                break;
            case nameof(ContentViewModel.ContentReady):
            case nameof(ContentViewModel.IsLoading):
            case nameof(ContentViewModel.LibraryEmpty):
                UpdateEmptyState();
                UpdateStatus();
                break;
            case nameof(ContentViewModel.Timeline):
                UpdateTimeline();
                break;
            case nameof(ContentViewModel.ToolbarSortType):
            case nameof(ContentViewModel.ToolbarSortOrder):
            case nameof(ContentViewModel.IsFixedAiResultView):
            case nameof(ContentViewModel.IsSmartAlbumView):
                UpdateToolbarLabels();
                break;
        }
    }

    void OnRowsReset()
    {
        UpdateTimeline();
        if (_vm is { IsMapView: true, TempViewMode: not "map" } && MapHost.Content is PhotoMapView map) _ = map.Load(_vm.MapRestoreView);
        else if (_vm?.TempViewMode != "map") _mapStale = true;
        _ctx.ActiveIndex = _vm?.SelectedIndex ?? -1;
        Gallery.GroupedHint = _vm?.IsGrouped ?? false;
        Gallery.Invalidate(resetOffset: true);
        UpdateEmptyState();
        UpdateStatus();
        UpdateToolbarLabels();
        UpdatePreview();
    }

    void OnDedupStatuses() => Gallery.RefreshVisible();

    void OnRowsUpdated()
    {
        UpdateTimeline();
        Gallery.InvalidateGeometry();
        Gallery.RefreshVisible();
        UpdateStatus();
        UpdatePreview();
    }

    void OnFileMetaChanged(FileItem item)
    {
        Gallery.RefreshVisible();
        if (ReferenceEquals(item, _vm?.SelectedFile)) UpdateStatus();
    }

    void OnScrollToFile(int index, bool center)
    {
        if (_vm is null) return;
        int row = _vm.RowOfFileIndex(index);
        Dispatcher.UIThread.Post(() => Gallery.ScrollIntoView(row, center), DispatcherPriority.Background);
    }

    void OnScrollRestore(double offset) => Dispatcher.UIThread.Post(() => Gallery.Offset = offset, DispatcherPriority.Background);

    void OnGalleryPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == VirtualGrid.OffsetProperty || e.Property == VirtualGrid.ExtentProperty || e.Property == VirtualGrid.ViewportProperty)
        {
            if (_vm is not null && e.Property == VirtualGrid.OffsetProperty)
            {
                _vm.ScrollOffset = Gallery.Offset;
                StopHoverPreview();
            }
            UpdateScrollBar();
        }
    }

    void UpdateScrollBar()
    {
        GalleryScroll.SetScroll(Gallery.Offset, Gallery.Extent, Gallery.Viewport);
        GalleryScroll.IsVisible = _vm is { IsFilmstripView: false, IsMapView: false, LibraryEmpty: false } && _vm.FileCount > 0;
        if (_vm is not null) GalleryScroll.SelectedIndex = _vm.SelectedIndex < 0 ? -1 : _vm.IsGrouped ? _vm.RowOfFileIndex(_vm.SelectedIndex) : _vm.SelectedIndex;
    }

    /// <summary>Timeline markers: dates for plain lists, group labels for grouped ones, none for AI result lists.</summary>
    void UpdateTimeline()
    {
        if (_vm is null) return;
        List<TimelineMarker> markers;
        if (_vm.IsGrouped) markers = _vm.Groups.Select(g => new TimelineMarker(g.RowIndex, null, null, null, g.Label)).ToList();
        else if (_vm.IsFixedAiResultView || _vm.Query.Source == QuerySource.Search) markers = [];
        else markers = _vm.Timeline.Select(t => new TimelineMarker(t.Position, t.Year, t.Month, t.Date, null)).ToList();
        GalleryScroll.SetMarkers(markers, _vm.RowCount);
    }

    async Task SelectTimelineRow(long row)
    {
        if (_vm is null) return;
        int fileIndex = _vm.IsGrouped ? _vm.FileIndexOfRow((int)row) : (int)row;
        if (_vm.IsGrouped && fileIndex < 0)
        {
            // Group header or unloaded row: take the next item row.
            for (int r = (int)row; r < _vm.RowCount && fileIndex < 0; r++)
            {
                if (_vm.IsGroupRow(r)) continue;
                await _vm.FetchRows(r, r + 1);
                fileIndex = _vm.FileIndexOfRow(r);
            }
        }
        if (fileIndex < 0) return;
        await _vm.EnsureFile(fileIndex);
        _vm.SelectIndex(fileIndex, center: true);
    }

    // ---------------------------------------------------------------------------------
    // Grid settings / layout
    // ---------------------------------------------------------------------------------

    void ApplyGridSettings()
    {
        if (_vm is null) return;
        var grid = Settings.Settings.Grid;
        var style = (GridStyle)Math.Clamp(grid.Style, 0, 3);
        _ctx.Style = style;
        _ctx.Scaling = grid.Scaling;
        _ctx.SquareCorners = grid.ThumbnailCorners == 1;
        _ctx.LabelPrimary = grid.LabelPrimary;
        _ctx.LabelSecondary = grid.LabelSecondary;
        _ctx.ThumbnailBadge = grid.ThumbnailBadge;
        _ctx.GridSize = _vm.GridSize;
        _ctx.SelectMode = _vm.SelectMode;
        _ctx.ActiveIndex = _vm.SelectedIndex;
        _ctx.IsFilmstrip = _vm.IsFilmstripView;
        Gallery.Style = style;
        Gallery.ItemSize = _vm.GridSize;
        Gallery.LabelHeight = (grid.LabelPrimary > 0 ? 16 : 0) + (grid.LabelSecondary > 0 ? 16 : 0) + 2;
        Gallery.RefreshVisible();
        UpdateLayoutMode();
    }

    /// <summary>Strip length for the filmstrip (itemSize in Content.vue).</summary>
    double FilmstripSize()
    {
        var grid = Settings.Settings.Grid;
        double size = _vm?.GridSize ?? 160;
        return grid.Style switch
        {
            0 => size + 20 + (grid.LabelPrimary > 0 ? 16 : 0) + (grid.LabelSecondary > 0 ? 16 : 0),
            1 => size + 4,
            _ => size,
        };
    }

    void UpdateLayoutMode()
    {
        if (_vm is null) return;
        bool filmstrip = _vm.IsFilmstripView && !_vm.IsMapView;
        bool vertical = _vm.IsFilmstripVertical;
        _ctx.IsFilmstrip = filmstrip;
        Gallery.IsFilmstrip = filmstrip;
        Gallery.IsVerticalFilmstrip = filmstrip && vertical;

        var layout = GalleryLayout;
        layout.RowDefinitions.Clear();
        layout.ColumnDefinitions.Clear();
        foreach (var c in new Control[] { GridHost, FilmstripGap, PreviewPane })
        {
            Grid.SetRow(c, 0);
            Grid.SetColumn(c, 0);
        }
        FilmstripGap.IsVisible = PreviewPane.IsVisible = filmstrip;
        FilmstripNav.IsVisible = filmstrip;
        if (filmstrip)
        {
            int pos = Settings.Settings.Grid.PreviewPosition;
            double strip = FilmstripSize();
            // Positions: 0 strip on top, 1 strip at the bottom, 2 strip left, 3 strip right.
            bool stripFirst = pos is 0 or 2;
            var defs = new[] { new GridLength(strip), new GridLength(4), new GridLength(1, GridUnitType.Star) };
            if (!stripFirst) Array.Reverse(defs);
            int stripIndex = stripFirst ? 0 : 2, previewIndex = stripFirst ? 2 : 0;
            if (vertical)
            {
                foreach (var d in defs) layout.ColumnDefinitions.Add(new ColumnDefinition(d));
                Grid.SetColumn(GridHost, stripIndex);
                Grid.SetColumn(FilmstripGap, 1);
                Grid.SetColumn(PreviewPane, previewIndex);
            }
            else
            {
                foreach (var d in defs) layout.RowDefinitions.Add(new RowDefinition(d));
                Grid.SetRow(GridHost, stripIndex);
                Grid.SetRow(FilmstripGap, 1);
                Grid.SetRow(PreviewPane, previewIndex);
            }
            NavPrevIcon.Kind = vertical ? "arrow-up" : "arrow-left";
            NavNextIcon.Kind = vertical ? "arrow-down" : "arrow-right";
            NavPrev.HorizontalAlignment = vertical ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            NavPrev.VerticalAlignment = vertical ? VerticalAlignment.Top : VerticalAlignment.Center;
            NavNext.HorizontalAlignment = vertical ? HorizontalAlignment.Center : HorizontalAlignment.Right;
            NavNext.VerticalAlignment = vertical ? VerticalAlignment.Bottom : VerticalAlignment.Center;
        }

        // In a map-cluster temp view the grid shows the cluster's photos; "back" returns to the map.
        bool map = _vm.IsMapView && _vm.TempViewMode != "map";
        GalleryLayout.IsVisible = !map;
        MapHost.IsVisible = map;
        if (map && (MapHost.Content is null || _mapStale))
        {
            _mapStale = false;
            MapHost.Content = MapFactory?.Invoke(_vm) ?? Placeholder("sidebar.map");
        }
        if (!_vm.IsMapView && MapHost.Content is not null) MapHost.Content = null;
        QuickViewPane.IsVisible = _vm.QuickViewVisible && _vm.SelectedFile is not null;
        UpdatePreview();
        UpdateNavButtons();
        UpdateScrollBar();
        if (_vm.SelectedIndex >= 0) OnScrollToFile(_vm.SelectedIndex, filmstrip);
    }

    static Control Placeholder(string key) => new TextBlock
    {
        Text = L.Get(key), Opacity = 0.3, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    void UpdatePreview()
    {
        if (_vm is null) return;
        string kind = _vm.QuickViewVisible ? "quick-view" : _vm.IsFilmstripView && !_vm.IsMapView ? "filmstrip" : "";
        if (kind != _previewKind)
        {
            (QuickViewPane.Child as IDisposable)?.Dispose();
            (PreviewPane.Child as IDisposable)?.Dispose();
            QuickViewPane.Child = null;
            PreviewPane.Child = null;
            _previewKind = kind;
            if (kind == "quick-view") QuickViewPane.Child = PreviewFactory?.Invoke(kind, _vm);
            else if (kind == "filmstrip") PreviewPane.Child = PreviewFactory?.Invoke(kind, _vm);
        }
        QuickViewPane.IsVisible = _vm.QuickViewVisible && _vm.SelectedFile is not null;
    }

    void UpdateNavButtons()
    {
        if (_vm is null) return;
        NavPrev.Opacity = _vm.SelectedIndex > 0 ? 1 : 0.3;
        NavNext.Opacity = _vm.SelectedIndex < _vm.FileCount - 1 ? 1 : 0.3;
    }

    void OnNavPrev(object? sender, RoutedEventArgs e) => _vm?.Navigate(false);
    void OnNavNext(object? sender, RoutedEventArgs e) => _vm?.Navigate(true);

    // ---------------------------------------------------------------------------------
    // Right panel
    // ---------------------------------------------------------------------------------

    void UpdateRightPanel()
    {
        if (_vm is null) return;
        var content = _vm.RightPanelContent;
        RightArea.IsVisible = content is not null;
        if (content != _rightContent)
        {
            (RightPanel.Content as IDisposable)?.Dispose();
            _rightContent = content;
            RightPanel.Content = content is null ? null : RightPanelFactory?.Invoke(content, _vm) ?? Placeholder("toolbar.tooltip.show_info");
        }
        RightPanel.Width = Math.Clamp(Settings.RightPanel.Width, 280, 720);
        InfoButton.Tooltip = L.Get(_vm.IsInfoPanelOpen ? "toolbar.tooltip.hide_info" : "toolbar.tooltip.show_info");
        InfoButton.Shortcut = Shortcuts.Label("meta.info");
    }

    void OnRightSplitterPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control splitter) return;
        _dragSplitter = splitter;
        _dragStart = e.GetPosition(this);
        _dragStartWidth = RightPanel.Bounds.Width;
        splitter.Classes.Add("dragging");
        e.Pointer.Capture(splitter);
        e.Handled = true;
    }

    void OnRightSplitterMoved(object? sender, PointerEventArgs e)
    {
        if (_dragSplitter is null) return;
        double width = Math.Clamp(_dragStartWidth - (e.GetPosition(this).X - _dragStart.X), 280, Math.Max(280, Bounds.Width - 320));
        Settings.RightPanel.Width = Math.Round(width);
        RightPanel.Width = width;
    }

    void OnRightSplitterReleased(object? sender, PointerReleasedEventArgs e)
    {
        _dragSplitter?.Classes.Remove("dragging");
        e.Pointer.Capture(null);
        _dragSplitter = null;
    }

    // ---------------------------------------------------------------------------------
    // Toolbar
    // ---------------------------------------------------------------------------------

    void UpdateToolbarLabels()
    {
        if (_vm is null) return;
        var sortLabels = L.Array("toolbar.filter.sort_type_options");
        SortLabel.Text = _vm.IsFixedAiResultView
            ? (L.Has("toolbar.filter.similarity") ? L.Get("toolbar.filter.similarity") : "Similarity")
            : sortLabels.ElementAtOrDefault(_vm.ToolbarSortType) ?? "";
        var groupLabels = L.Array("toolbar.filter.group_type_options");
        GroupLabel.Text = groupLabels.ElementAtOrDefault(_vm.IsFixedAiResultView ? 0 : _vm.EffectiveGroupBy) ?? "";
    }

    void UpdateBreadcrumb()
    {
        Breadcrumb.Children.Clear();
        if (_vm is null || string.IsNullOrEmpty(_vm.Title)) return;
        var segments = _vm.Title.Split(" > ");
        bool highlight = _vm.TempViewMode != "none";
        for (int i = 0; i < segments.Length; i++)
        {
            if (i > 0) Breadcrumb.Children.Add(new Icon { Kind = "arrow-right", Width = 14, Height = 14, Opacity = 0.4 });
            int index = i;
            bool last = i == segments.Length - 1;
            var text = new TextBlock { Text = segments[i], FontSize = 16, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            if (highlight && last) text.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("PrimaryBrush"));
            if (segments.Length > 1 || highlight)
            {
                var button = new Button { Classes = { "sidebar", "compact" }, Margin = new Thickness(0), Padding = new Thickness(4, 0), Content = text };
                button.Click += (_, _) => _vm?.TitleSegmentClicked(index);
                Breadcrumb.Children.Add(button);
            }
            else
            {
                text.Margin = new Thickness(4, 0);
                Breadcrumb.Children.Add(text);
            }
        }
    }

    void OnBackClick(object? sender, RoutedEventArgs e) => _ = _vm?.ExitTempView();
    void OnTitleIconClick(object? sender, RoutedEventArgs e) => _ = _vm?.TitleClicked();
    void OnFileTypeClick(object? sender, RoutedEventArgs e) { if (_vm is not null) Menus.Show(FileTypeButton, _vm.FileTypeMenu()); }
    void OnSortClick(object? sender, RoutedEventArgs e) { if (_vm is not null) Menus.Show(SortButton, _vm.SortMenu()); }
    void OnGroupClick(object? sender, RoutedEventArgs e) { if (_vm is not null) Menus.Show(GroupButton, _vm.GroupMenu()); }
    void OnGridStyleClick(object? sender, RoutedEventArgs e) => _vm?.CycleGridStyle();
    void OnFilmstripClick(object? sender, RoutedEventArgs e) => _vm?.ToggleFilmstripView();
    void OnMapClick(object? sender, RoutedEventArgs e) => _ = _vm?.ToggleMapView();
    void OnSelectModeClick(object? sender, RoutedEventArgs e) { if (_vm is not null) _vm.SetSelectMode(!_vm.SelectMode); }
    void OnDedupClick(object? sender, RoutedEventArgs e) => _vm?.ToggleDedupPanel();
    void OnInfoClick(object? sender, RoutedEventArgs e) => _vm?.ToggleInfoPanel();

    // ---------------------------------------------------------------------------------
    // Empty state / status bar / scan progress
    // ---------------------------------------------------------------------------------

    void UpdateEmptyState()
    {
        if (_vm is null) return;
        bool empty = _vm.ContentReady && !_vm.IsLoading && !_vm.LibraryEmpty && _vm.FileCount == 0;
        EmptyState.IsVisible = empty;
        if (!empty) return;
        EmptyText.Text = _vm.EmptyMessage;
        EmptyHint.Text = _vm.EmptyHint;
        EmptyHint.IsVisible = !string.IsNullOrEmpty(_vm.EmptyHint);
    }

    void UpdateStatus()
    {
        StatusItems.Children.Clear();
        if (_vm is null || _vm.LibraryEmpty) return;
        void Item(string icon, string text)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            panel.Children.Add(new Icon { Kind = icon, Width = 14, Height = 14, VerticalAlignment = VerticalAlignment.Center });
            panel.Children.Add(new TextBlock { Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            StatusItems.Children.Add(panel);
        }
        if (_vm.FileCount == 0)
        {
            if (_vm.ContentReady && !_vm.IsLoading && _vm.TotalCount == 0) Item("list", L.Get("tooltip.not_found.files"));
            return;
        }
        var summary = L.T("statusbar.files_summary", ("count", Fmt.Number(_vm.TotalCount)), ("size", Fmt.FileSize(_vm.TotalSize)));
        Item("list", _vm.SelectedIndex >= 0 ? $"{Fmt.Number(_vm.SelectedIndex + 1)}/{summary}" : summary);
        if (_vm.SelectedFile is not { } item) return;
        var f = item.File;
        Item(item.IsVideo ? "video" : "photo", $"{Fmt.ShortenFilename(f.Name, 32)} ({Fmt.FileSize(f.Size)})");
        Item("aspect-ratio", Fmt.Dimension(f.Width, f.Height, true));
        Item("calendar-day", Fmt.Timestamp(f.TakenDate, L.Get("format.date_time")));
        if (!string.IsNullOrEmpty(f.EModel))
            Item("camera", string.IsNullOrEmpty(f.ELensModel) ? f.EModel : $"{f.EModel} ({f.ELensModel})");
        var capture = Fmt.CaptureSettings(f.EFocalLength, f.EExposureTime, f.EFNumber, f.EIsoSpeed, f.EExposureBias);
        if (!string.IsNullOrWhiteSpace(capture)) Item("camera-aperture", capture);
        if (!string.IsNullOrEmpty(f.GeoName)) Item("map-pin", f.GeoName);
    }

    void UpdateScan()
    {
        var indexing = IndexingService.Instance;
        Dispatcher.UIThread.Post(() =>
        {
            bool show = indexing.ShowTopProgress;
            ScanProgress.IsVisible = show;
            if (show) ScanProgress.Value = indexing.ProgressPercent();
            ScanBadge.IsVisible = indexing.IsAnyIndexing;
            ScanIcon.Kind = indexing.Status == 2 ? "update-dot" : "update";
            ScanIcon.Classes.Set("spin", indexing.Status == 1);
            ScanText.Text = indexing.ProgressText();
        });
    }

    // ---------------------------------------------------------------------------------
    // Keyboard / wheel
    // ---------------------------------------------------------------------------------

    void OnContentKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || _vm is null) return;
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox) return;
        if (Services.Dialogs.ActiveWindow is { } w && w.FindControl<DialogHost>("Dialogs") is { HasDialog: true }) return;
        if (_vm.HandleKey(e)) e.Handled = true;
    }

    int NextIndexByRow(int fileIndex, bool down, bool page)
    {
        if (_vm is null || _source is null) return -1;
        int row = _vm.RowOfFileIndex(fileIndex);
        int next = Gallery.NextRow(row, down, page, r => !_vm.IsGroupRow(r));
        if (next < 0)
        {
            // Plain fixed grid: move by one line of columns.
            int target = fileIndex + (down ? Gallery.Columns : -Gallery.Columns);
            return target >= 0 && target < _vm.FileCount ? target : fileIndex;
        }
        return _vm.FileIndexOfRow(next) is var idx and >= 0 ? idx : fileIndex;
    }

    void OnContentWheel(object? sender, PointerWheelEventArgs e)
    {
        if (_vm is null || (e.KeyModifiers & KeyModifiers.Control) == 0 || _vm.ActivePreviewMode != "none") return;
        _vm.SetGridSize(_vm.GridSize + (e.Delta.Y > 0 ? 10 : -10));
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not TextBox) Focus();
    }

    // ---------------------------------------------------------------------------------
    // Cells
    // ---------------------------------------------------------------------------------

    internal void OnCellClicked(ThumbnailCell cell, KeyModifiers modifiers)
    {
        if (_vm is null || cell.FileIndex < 0) return;
        Focus();
        _ = _vm.ItemClicked(cell.FileIndex, modifiers);
    }

    internal void OnCellDoubleClicked(ThumbnailCell cell, KeyModifiers modifiers)
    {
        if (_vm is null || cell.FileIndex < 0) return;
        _vm.ItemDoubleClicked(cell.FileIndex, modifiers);
    }

    internal void OnCellSelectToggled(ThumbnailCell cell, bool shift)
    {
        if (_vm is null || cell.FileIndex < 0) return;
        _ = _vm.ToggleItemSelection(cell.FileIndex, shift);
    }

    internal void OnCellMenu(ThumbnailCell cell, Point position)
    {
        if (_vm is null || cell.Item is not { } item || cell.FileIndex < 0) return;
        List<MenuSpec> specs;
        if (_vm.SelectMode && item.IsSelected && _vm.SelectedCount > 0) specs = FileMenu.Selection(_vm);
        else
        {
            if (!_vm.SelectMode) _vm.SelectedIndex = cell.FileIndex;
            specs = FileMenu.Single(_vm, item, cell.FileIndex);
        }
        var flyout = new MenuFlyout { Placement = PlacementMode.Pointer };
        foreach (var control in Menus.Build(specs)) flyout.Items.Add(control);
        flyout.ShowAt(cell, true);
    }

    internal async void OnCellDragStarted(ThumbnailCell cell, PointerPressedEventArgs press)
    {
        if (_vm is null || cell.Item is not { } item) return;
        List<FileId> ids = _vm.SelectMode && item.IsSelected ? _vm.SelectedIds.ToList() : [item.Id];
        if (ids.Count == 0) return;
        ContentDrag.Current = ids;
        _ctx.DraggedIds = ids.ToHashSet();
        Gallery.RefreshVisible();
        AppEvents.Publish("content-items-drag-state", true);
        try
        {
            var data = new DataTransfer();
            var paths = ids.Count == 1 && item.FilePath is { } p ? new[] { p } : [];
            var top = TopLevel.GetTopLevel(this);
            if (top?.StorageProvider is { } storage)
            {
                foreach (var path in paths)
                    if (await storage.TryGetFileFromPathAsync(path) is { } file) data.Add(DataTransferItem.CreateFile(file));
            }
            await DragDrop.DoDragDropAsync(press, data, DragDropEffects.Copy | DragDropEffects.Move);
        }
        catch (Exception e) { Log.Error($"Drag failed: {e.Message}"); }
        finally
        {
            ContentDrag.Current = null;
            _ctx.DraggedIds = new HashSet<FileId>();
            Gallery.RefreshVisible();
            AppEvents.Publish("content-items-drag-state", false);
        }
    }

    // ---- Hover preview (Thumbnail.vue startVideoPreview) ------------------------------

    VideoPlayer? _hoverPlayer;
    ThumbnailCell? _hoverCell;
    IDisposable? _hoverTimer;

    internal void OnCellHover(ThumbnailCell cell, bool entered)
    {
        _hoverTimer?.Dispose();
        _hoverTimer = null;
        if (!entered)
        {
            if (ReferenceEquals(cell, _hoverCell)) StopHoverPreview();
            return;
        }
        if (cell.Item is not { } item || _vm is null || false) return;
        string? path = item.IsVideo ? item.FilePath : item.File.MediaSubtype == "live_photo" ? item.File.LivePhotoVideoPath : null;
        if (string.IsNullOrEmpty(path)) return;
        _hoverTimer = DispatcherTimer.RunOnce(() => StartHoverPreview(cell, item, path), TimeSpan.FromMilliseconds(400));
    }

    void StartHoverPreview(ThumbnailCell cell, FileItem item, string path)
    {
        if (!cell.IsPointerOver || !ReferenceEquals(cell.Item, item)) return;
        StopHoverPreview();
        var rect = cell.ImageRect;
        if (cell.TranslatePoint(rect.TopLeft, HoverLayer) is not { } origin) return;
        _hoverCell = cell;
        _hoverPlayer = new VideoPlayer { ShowControlBar = false, Width = rect.Width, Height = rect.Height, Rotate = item.Rotate, ClipToBounds = true };
        Canvas.SetLeft(_hoverPlayer, origin.X);
        Canvas.SetTop(_hoverPlayer, origin.Y);
        HoverLayer.Children.Add(_hoverPlayer);
        _hoverPlayer.OpenMuted(path);
    }

    void StopHoverPreview()
    {
        _hoverCell = null;
        if (_hoverPlayer is null) return;
        _hoverPlayer.Dispose();
        HoverLayer.Children.Remove(_hoverPlayer);
        _hoverPlayer = null;
    }

    internal void OnGroupSelectionToggled(GridRow row, bool selected) => _ = _vm?.ToggleGroupSelection(row, selected);

    // ---------------------------------------------------------------------------------
    // External drops (import)
    // ---------------------------------------------------------------------------------

    void OnDragOver(object? sender, DragEventArgs e)
    {
        if (ContentDrag.Current is not null)
        {
            e.DragEffects = DragDropEffects.None;
            return;
        }
        bool hasFiles = e.DataTransfer.Contains(DataFormat.File);
        bool accept = hasFiles && _vm?.AcceptsDrops == true;
        e.DragEffects = accept ? DragDropEffects.Copy : DragDropEffects.None;
        DropOverlay.IsVisible = accept;
        e.Handled = true;
    }

    async void OnDrop(object? sender, DragEventArgs e)
    {
        DropOverlay.IsVisible = false;
        if (_vm is null || ContentDrag.Current is not null) return;
        e.Handled = true;
        var files = e.DataTransfer.TryGetFiles();
        var paths = files?.Select(f => f.TryGetLocalPath()).Where(p => p is not null).Cast<string>().ToList() ?? [];
        if (paths.Count == 0) return;
        if (!_vm.AcceptsDrops)
        {
            await Services.Dialogs.Alert(L.Get("msgbox.drop_import.title"), L.Get("msgbox.drop_import.message"));
            return;
        }
        await _vm.ImportPaths(paths);
    }

    // ---------------------------------------------------------------------------------
    // Grid source
    // ---------------------------------------------------------------------------------

    sealed class GallerySource(ContentView view, ContentViewModel vm, GridCellContext ctx) : IVirtualGridSource
    {
        public int RowCount => vm.RowCount;
        public bool IsGroupRow(int row) => vm.IsGroupRow(row);
        public double AspectRatio(int row) => vm.AspectRatioOfRow(row);

        public Control CreateCell(bool isGroup)
        {
            if (isGroup)
            {
                var header = new GroupHeaderCell();
                header.SelectionToggled += view.OnGroupSelectionToggled;
                return header;
            }
            var cell = new ThumbnailCell(ctx);
            cell.Clicked += view.OnCellClicked;
            cell.DoubleClicked += view.OnCellDoubleClicked;
            cell.SelectToggled += view.OnCellSelectToggled;
            cell.MenuRequested += view.OnCellMenu;
            cell.DragStarted += view.OnCellDragStarted;
            cell.HoverChanged += view.OnCellHover;
            return cell;
        }

        public void BindCell(Control cell, int row)
        {
            if (cell is GroupHeaderCell header)
            {
                if (vm.RowAt(row) is { } groupRow)
                    header.Bind(groupRow, groupRow.Icon ?? "files", groupRow.Label, vm.SelectMode, vm.GroupSelectedCount(groupRow.GroupId), false);
                return;
            }
            if (cell is ThumbnailCell thumb)
            {
                int index = vm.FileIndexOfRow(row);
                thumb.Bind(vm.FileAt(index), index);
            }
        }

        public void UnbindCell(Control cell)
        {
            if (cell is ThumbnailCell thumb) thumb.Unbind();
        }
    }
}
