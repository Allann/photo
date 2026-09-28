using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;
using Photo.Desktop.ViewModels;
using Photo.Desktop.Views.Dialogs;

namespace Photo.Desktop.Views;

public partial class MainWindow : Window
{
    const double RailWidth = 64;
    const double MinPanelWidth = 240;
    const double MaxPanelWidth = 640;
    const double MinTrayHeight = 120;

    static UiSettings Settings => UiSettings.Instance;
    MainViewModel? _vm;
    Control? _dragSplitter;
    Point _dragStart;
    double _dragStartValue;

    public MainWindow()
    {
        InitializeComponent();
        Services.Dialogs.Register(this, Dialogs);
        ContentView.RightPanelFactory = (kind, content) => kind switch
        {
            "info" => new Panels.FileInfoPanel(content),
            "selection" => new Panels.SelectionPanel(content),
            "dedup" => new Panels.DedupPane(content),
            _ => null,
        };
        ContentView.PreviewFactory = (kind, content) =>
        {
            var viewer = new MediaViewer(new ContentMediaHost(content, kind == "filmstrip"),
                kind == "filmstrip" ? MediaViewerMode.Filmstrip : MediaViewerMode.QuickView);
            content.PreviewZoom = zoomIn => { if (zoomIn) viewer.ZoomIn(); else viewer.ZoomOut(); };
            content.PreviewTogglePlay = viewer.TogglePlay;
            return viewer;
        };
        ContentView.MapFactory = content =>
        {
            var map = new PhotoMapView(() => content.Query, content.MapRestoreView);
            content.MapRestoreView = null;
            map.FileSelected += async id =>
            {
                int index = await content.ResolveFileIndex(id);
                if (index >= 0) await content.ItemClicked(index, global::Avalonia.Input.KeyModifiers.None);
            };
            map.FilePreviewed += async id =>
            {
                int index = await content.ResolveFileIndex(id);
                if (index >= 0) content.ItemDoubleClicked(index, global::Avalonia.Input.KeyModifiers.None);
            };
            map.ClusterOpened += (ids, view) => _ = content.EnterMapClusterView(ids, view);
            return map;
        };
        Panels.AlbumTreeView.DropHandler = (ids, albumId, path, copy) =>
            (DataContext as MainViewModel)?.Content.DropOnFolder(ids, albumId, path, copy) ?? Task.CompletedTask;
        Panels.FileInfoPanel.MapViewFactory = (position, label) => new PhotoMapView(position, label);
        Settings.LeftPanel.PropertyChanged += OnLayoutSettingChanged;
        Settings.CollectionTray.PropertyChanged += OnLayoutSettingChanged;
        ApplyLayout();
        WindowSetup.Apply(this);
        WindowStateStore.Track(this, "main");
        AddHandler(KeyDownEvent, OnWindowKeyDown, global::Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) _vm.PropertyChanged -= OnViewModelChanged;
        _vm = DataContext as MainViewModel;
        if (_vm is not null) _vm.PropertyChanged += OnViewModelChanged;
    }

    protected override void OnClosed(EventArgs e)
    {
        Settings.LeftPanel.PropertyChanged -= OnLayoutSettingChanged;
        Settings.CollectionTray.PropertyChanged -= OnLayoutSettingChanged;
        base.OnClosed(e);
    }

    void OnLayoutSettingChanged(object? sender, PropertyChangedEventArgs e) => ApplyLayout();

    void ApplyLayout()
    {
        LeftPane.Width = Settings.LeftPanel.Show ? Math.Clamp(Settings.LeftPanel.Width, RailWidth + MinPanelWidth, RailWidth + MaxPanelWidth) : RailWidth;
        Tray.Height = Settings.CollectionTray.Expanded ? Math.Max(MinTrayHeight, Settings.CollectionTray.Height) : 40;
    }

    void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.RecoveryFilePath) && _vm?.RecoveryFilePath is not null)
            _ = ShowRecovery(_vm.RecoveryFilePath);
    }

    async Task ShowRecovery(string path)
    {
        var result = await Services.Dialogs.Show(new IndexRecoveryDialog(path), this);
        if (_vm is null) return;
        if (result is bool skip) await _vm.ContinueRecovery(skip);
        else _vm.CancelRecovery();
    }

    // ---- Splitters -----------------------------------------------------------------------

    void OnSplitterPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control splitter || !splitter.IsEnabled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _dragSplitter = splitter;
        _dragStart = e.GetPosition(this);
        _dragStartValue = splitter == LeftSplitter ? LeftPane.Bounds.Width : Tray.Bounds.Height;
        splitter.Classes.Add("dragging");
        e.Pointer.Capture(splitter);
        e.Handled = true;
    }

    void OnSplitterMoved(object? sender, PointerEventArgs e)
    {
        if (_dragSplitter is null || sender != _dragSplitter) return;
        var pos = e.GetPosition(this);
        if (_dragSplitter == LeftSplitter)
        {
            double width = Math.Clamp(_dragStartValue + pos.X - _dragStart.X, RailWidth + MinPanelWidth, RailWidth + MaxPanelWidth);
            Settings.LeftPanel.Width = Math.Round(width);
        }
        else
        {
            double max = Math.Max(MinTrayHeight, PanelArea.Bounds.Height - 160);
            Settings.CollectionTray.Height = Math.Round(Math.Clamp(_dragStartValue - (pos.Y - _dragStart.Y), MinTrayHeight, max));
        }
    }

    void OnSplitterReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragSplitter is null) return;
        _dragSplitter.Classes.Remove("dragging");
        e.Pointer.Capture(null);
        _dragSplitter = null;
    }

    // ---- Library switcher / settings --------------------------------------------------------

    void OnLibraryButtonClick(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_vm is null) return;
        var items = new List<MenuSpec>();
        var current = LibrarySession.Current.LibraryId;
        foreach (var library in _vm.VisibleLibraries)
        {
            var lib = library;
            bool selected = lib.Id == current;
            items.Add(new MenuSpec(lib.Name, () => { if (!selected) _ = _vm.SwitchLibrary(lib.Id); }) { Icon = selected ? "dot" : null });
        }
        items.Add(MenuSpec.Separator);
        items.Add(new MenuSpec(Loc.Instance.Get("menu.library.manage"), () => _ = ManageLibraries()));
        Menus.Show(LibraryButton, items);
    }

    async Task ManageLibraries()
    {
        if (_vm is null) return;
        var switchTo = await Services.Dialogs.Show(new ManageLibrariesDialog(), this) as string;
        AppEvents.Publish("libraries-changed");
        if (switchTo is not null) await _vm.SwitchLibrary(switchTo);
    }

    void OnSettingsClick(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e) => SettingsWindow.Open(this);

    void OnPhotographyToolsClick(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_vm is not null) PhotographyToolsPrototypeWindow.Open(this, _vm.Content);
    }

    // ---- Keyboard ------------------------------------------------------------------------

    void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (_vm is null || Dialogs.HasDialog) return;
        if (FocusManager?.GetFocusedElement() is TextBox) return;
        if (Shortcuts.Matches("app.search", e))
        {
            e.Handled = true;
            if (_vm.LibraryEmpty || _vm.DatabaseCorrupted == true) return;
            if (Settings.Main.SidebarIndex == Sidebar.Search && Settings.LeftPanel.Show)
                AppEvents.Publish("focus-search-input");
            else
            {
                Settings.Main.SidebarIndex = Sidebar.Search;
                Settings.LeftPanel.Show = true;
                Dispatcher.UIThread.Post(() => AppEvents.Publish("focus-search-input"), DispatcherPriority.Background);
            }
            return;
        }
        if (Shortcuts.Matches("app.preferences", e))
        {
            e.Handled = true;
            SettingsWindow.Open(this);
            return;
        }
        int scaleStep = Shortcuts.Matches("app.scale.increase", e) ? 1 : Shortcuts.Matches("app.scale.decrease", e) ? -1 : Shortcuts.Matches("app.scale.reset", e) ? 0 : int.MinValue;
        if (scaleStep != int.MinValue)
        {
            e.Handled = true;
            var values = UiSettings.ScaleValues;
            int index = Array.IndexOf(values, Settings.Settings.Scale);
            if (index < 0) index = Array.IndexOf(values, 1.0);
            Settings.Settings.Scale = scaleStep == 0 ? 1 : values[Math.Clamp(index + scaleStep, 0, values.Length - 1)];
            return;
        }
        if (Shortcuts.Matches("app.sidebar.toggle", e))
        {
            e.Handled = true;
            _vm.ToggleLeftPanel();
        }
    }
}
