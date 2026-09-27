using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Models;
using Photo.Desktop.Services;
using Photo.Desktop.ViewModels;

namespace Photo.Desktop.Views;

/// <summary>
/// Separate viewer window (ImageViewer.vue). Single mode follows the content selection; compare mode shows
/// 2 or 4 fixed files side by side with one shared toolbar for the active pane.
/// </summary>
public sealed class ImageViewerWindow : Window
{
    static ImageViewerWindow? _single;
    static Loc L => Loc.Instance;

    readonly ContentViewModel _vm;
    readonly List<MediaViewer> _viewers = [];
    readonly List<Border> _paneFrames = [];
    readonly TextBlock _status = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0), Opacity = 0.7 };
    int _activePane;

    /// <summary>Open (or focus) the single viewer window on the content selection.</summary>
    public static void OpenSingle(Window owner, ContentViewModel vm)
    {
        if (_single is { } existing)
        {
            existing.Activate();
            return;
        }
        _single = new ImageViewerWindow(vm, null);
        _single.Closed += (_, _) => _single = null;
        _single.Show(owner);
    }

    /// <summary>Compare 2–4 images.</summary>
    public static void OpenCompare(Window owner, ContentViewModel vm, IReadOnlyList<FileItem> files) =>
        new ImageViewerWindow(vm, files.Take(4).ToList()).Show(owner);

    ImageViewerWindow(ContentViewModel vm, List<FileItem>? compare)
    {
        _vm = vm;
        Title = L.Get("image_viewer.title");
        Width = 1100;
        Height = 760;
        MinWidth = 480;
        MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        try { Icon = new WindowIcon(global::Avalonia.Platform.AssetLoader.Open(new Uri("avares://Photo.Desktop/Assets/icon.ico"))); } catch { }
        this.Bind(BackgroundProperty, this.GetResourceObservable("Base300Brush"));
        this.Bind(ForegroundProperty, this.GetResourceObservable("BaseContent70Brush"));
        if (UiSettings.Instance.ImageViewer.IsFullScreen) WindowState = WindowState.FullScreen;

        var root = new Grid { RowDefinitions = new RowDefinitions("*,32") };

        Control content;
        if (compare is null)
        {
            var viewer = new MediaViewer(new ContentMediaHost(vm, filmstrip: false) { UseViewerZoomFit = true, CloseAction = Close }, MediaViewerMode.Window);
            _viewers.Add(viewer);
            content = viewer;
        }
        else
        {
            _compareFiles = compare;
            var grid = new Grid();
            int count = compare.Count;
            if (count >= 3)
            {
                grid.ColumnDefinitions = new ColumnDefinitions("*,*");
                grid.RowDefinitions = new RowDefinitions("*,*");
            }
            else grid.ColumnDefinitions = new ColumnDefinitions(string.Join(',', Enumerable.Repeat("*", Math.Max(1, count))));
            for (int i = 0; i < count; i++)
            {
                int pane = i;
                var host = new CompareHost(vm, compare, i) { CloseAction = Close };
                var viewer = new MediaViewer(host, MediaViewerMode.Window);
                _viewers.Add(viewer);
                var frame = new Border { Child = viewer, BorderThickness = new Thickness(1), Margin = new Thickness(1) };
                frame.AddHandler(PointerPressedEvent, (_, _) => SetActivePane(pane), global::Avalonia.Interactivity.RoutingStrategies.Tunnel);
                Grid.SetColumn(frame, count >= 3 ? i % 2 : i);
                Grid.SetRow(frame, count >= 3 ? i / 2 : 0);
                grid.Children.Add(frame);
                _paneFrames.Add(frame);
            }
            content = grid;
            SetActivePane(0);
        }
        Grid.SetRow(content, 0);
        root.Children.Add(content);
        var statusBar = new Border { Child = _status };
        statusBar.Bind(Border.BackgroundProperty, statusBar.GetResourceObservable("Base300_80Brush"));
        Grid.SetRow(statusBar, 1);
        root.Children.Add(statusBar);
        Content = root;

        foreach (var viewer in _viewers) viewer.ScaleChanged += _ => UpdateStatus();
        vm.PropertyChanged += OnVmChanged;
        Closed += (_, _) =>
        {
            vm.PropertyChanged -= OnVmChanged;
            foreach (var v in _viewers) v.Dispose();
        };
        KeyDown += OnKey;
        WindowSetup.Apply(this);
        WindowStateStore.Track(this, "viewer");
        UpdateStatus();
    }

    static void SetMargin(Control c, Thickness t) => c.Margin = t;

    void SetActivePane(int pane)
    {
        _activePane = pane;
        for (int i = 0; i < _paneFrames.Count; i++)
        {
            if (i == pane) _paneFrames[i].Bind(Border.BorderBrushProperty, _paneFrames[i].GetResourceObservable("Primary50Brush"));
            else _paneFrames[i].BorderBrush = Brushes.Transparent;
        }
        UpdateStatus();
    }

    void OnVmChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ContentViewModel.SelectedIndex) or nameof(ContentViewModel.FileCount)) UpdateStatus();
    }

    void UpdateStatus()
    {
        var viewer = _viewers.ElementAtOrDefault(_activePane);
        FileItem? file = _compareFiles is null ? _vm.SelectedFile : (viewer?.CurrentFile);
        if (file is null)
        {
            _status.Text = L.Get("tooltip.not_found.files");
            return;
        }
        var f = file.File;
        var parts = new List<string>();
        if (_compareFiles is null) parts.Add($"{Fmt.Number(_vm.SelectedIndex + 1)}/{Fmt.Number(_vm.TotalCount)}");
        parts.Add($"{Fmt.ShortenFilename(f.Name, 40)} ({Fmt.FileSize(f.Size)})");
        parts.Add(Fmt.Dimension(f.Width, f.Height, true));
        parts.Add(Fmt.Timestamp(f.TakenDate, L.Get("format.date_time")));
        if (viewer is not null && !file.IsVideo) parts.Add($"{viewer.DisplayScale * 100:0}%");
        if (!string.IsNullOrEmpty(f.EModel)) parts.Add(f.EModel);
        _status.Text = string.Join("    ", parts);
    }

    readonly List<FileItem>? _compareFiles;

    void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && WindowState == WindowState.FullScreen)
        {
            ToggleFullScreen();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.F11 || Shortcuts.Matches("view.fullScreen", e))
        {
            ToggleFullScreen();
            e.Handled = true;
            return;
        }
        if (Shortcuts.Matches("view.close", e))
        {
            Close();
            e.Handled = true;
            return;
        }
        if (_paneFrames.Count == 0)
        {
            // Single mode shares the content keyboard handling (navigation, marks, slideshow…).
            var previousPreview = _vm.PreviewZoom;
            var viewer = _viewers[0];
            _vm.PreviewZoom = zoomIn => { if (zoomIn) viewer.ZoomIn(); else viewer.ZoomOut(); };
            if (e.Key is Key.Left or Key.Up) { _vm.Navigate(false); e.Handled = true; }
            else if (e.Key is Key.Right or Key.Down or Key.Space && _vm.SelectedFile is { IsVideo: false }) { _vm.Navigate(true); e.Handled = true; }
            else if (_vm.HandleKey(e)) e.Handled = true;
            _vm.PreviewZoom = previousPreview;
        }
    }

    void ToggleFullScreen()
    {
        WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen;
        UiSettings.Instance.ImageViewer.IsFullScreen = WindowState == WindowState.FullScreen;
    }

    /// <summary>One pane of the compare view: navigates within the compared files.</summary>
    sealed class CompareHost(ContentViewModel vm, List<FileItem> files, int index) : IMediaViewerHost
    {
        int _index = index;
        bool _zoomFit = true;
        public Action? CloseAction { get; init; }
        public event Action? Changed;
        public FileItem? File => files.ElementAtOrDefault(_index);
        public int Index => _index;
        public int Count => files.Count;
        public bool IsSlideShow => false;
        public FileItem? NextFile => files.ElementAtOrDefault(_index + 1);

        public bool ZoomFit
        {
            get => _zoomFit;
            set
            {
                _zoomFit = value;
                Changed?.Invoke();
            }
        }

        public void Navigate(bool next)
        {
            int target = _index + (next ? 1 : -1);
            if (target < 0 || target >= files.Count) return;
            _index = target;
            Changed?.Invoke();
        }

        public void ToggleSlideShow() { }
        public void SlideShowVideoEnded() { }

        public void RunAction(string action)
        {
            if (File is not { } file) return;
            int contentIndex = Enumerable.Range(0, vm.FileCount).FirstOrDefault(i => vm.FileAt(i)?.Id == file.Id, -1);
            if (contentIndex >= 0) _ = vm.RunAction(action, contentIndex);
            Changed?.Invoke();
        }

        public void Close() => CloseAction?.Invoke();
        public IReadOnlyList<MenuSpec> FileMenu() => [];
    }
}
