using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Models;
using Photo.Desktop.Services;

namespace Photo.Desktop.Controls;

/// <summary>What a <see cref="MediaViewer"/> shows and controls (the content pane, the viewer window, compare panes).</summary>
public interface IMediaViewerHost
{
    FileItem? File { get; }
    int Index { get; }
    int Count { get; }
    bool IsSlideShow { get; }
    bool ZoomFit { get; set; }
    void Navigate(bool next);
    void ToggleSlideShow();
    void SlideShowVideoEnded();
    void RunAction(string action);
    void Close();
    /// <summary>The next file (prefetch), or null.</summary>
    FileItem? NextFile { get; }
    /// <summary>Raised when <see cref="File"/>, slideshow or zoom state changed.</summary>
    event Action? Changed;
    /// <summary>Full-file menu for the "more" button.</summary>
    IReadOnlyList<MenuSpec> FileMenu();
}

public enum MediaViewerMode { QuickView = 0, Filmstrip = 1, Window = 2 }

/// <summary>Image / video viewer with toolbar, overlay navigation and view background (MediaViewer.vue).</summary>
public sealed class MediaViewer : Grid, IDisposable
{
    static Loc L => Loc.Instance;
    static readonly Color[] Backgrounds =
    [
        Colors.Transparent, Color.Parse("#000000"), Color.Parse("#333333"), Color.Parse("#808080"), Color.Parse("#d3d3d3"), Color.Parse("#ffffff"),
    ];

    readonly IMediaViewerHost _host;
    readonly MediaViewerMode _mode;
    readonly Panel _mediaArea = new() { ClipToBounds = true };
    readonly ZoomImage _image = new();
    VideoPlayer? _video;
    VideoPlayer? _livePlayer;
    readonly Border _toolbar;
    readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
    readonly Button _prevOverlay, _nextOverlay;
    readonly Button _closeOverlay;
    readonly StackPanel _badges = new() { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
    readonly Button _liveButton;
    readonly TextBlock _error = new() { FontSize = 13, Opacity = 0.4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
    FileItem? _file;
    int _loadRequest;
    bool _hoverTop, _hoverBottom, _menuOpen;
    string _toolbarPosition = "top";

    public event Action<double>? ScaleChanged;
    public FileItem? CurrentFile => _file;
    public double DisplayScale => _file is { IsVideo: true } ? 1 : _image.DisplayScale;

    public MediaViewer(IMediaViewerHost host, MediaViewerMode mode)
    {
        _host = host;
        _mode = mode;
        ClipToBounds = true;
        RowDefinitions = new RowDefinitions("Auto,*,Auto");

        _image.ScaleChanged += s => ScaleChanged?.Invoke(s);
        _image.ZoomFitChanged += fit =>
        {
            if (_host.ZoomFit != fit) _host.ZoomFit = fit;
        };
        _image.NavigateRequested += next => { if (!_host.IsSlideShow) _host.Navigate(next); };
        _mediaArea.Children.Add(_image);
        _mediaArea.Children.Add(_error);
        _mediaArea.Children.Add(_badges);
        _mediaArea.ContextRequested += (_, e) =>
        {
            e.Handled = true;
            Menus.Show(_mediaArea, BackgroundMenu(), atPointer: true);
        };

        _prevOverlay = RoundButton("arrow-left", () => _host.Navigate(false));
        _prevOverlay.HorizontalAlignment = HorizontalAlignment.Left;
        _prevOverlay.Margin = new Thickness(8, 0);
        _nextOverlay = RoundButton("arrow-right", () => _host.Navigate(true));
        _nextOverlay.HorizontalAlignment = HorizontalAlignment.Right;
        _nextOverlay.Margin = new Thickness(8, 0);
        _prevOverlay.Opacity = _nextOverlay.Opacity = 0;
        if (mode != MediaViewerMode.Filmstrip)
        {
            _mediaArea.Children.Add(_prevOverlay);
            _mediaArea.Children.Add(_nextOverlay);
        }
        _closeOverlay = RoundButton("close", _host.Close);
        _closeOverlay.HorizontalAlignment = HorizontalAlignment.Right;
        _closeOverlay.VerticalAlignment = VerticalAlignment.Top;
        _closeOverlay.Margin = new Thickness(8);
        _mediaArea.Children.Add(_closeOverlay);

        _liveButton = new Button { Classes = { "btn" }, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(16), IsVisible = false, MinWidth = 0 };
        _liveButton.PointerEntered += (_, _) => _ = StartLivePreview();
        _liveButton.PointerExited += (_, _) => StopLivePreview();
        _mediaArea.Children.Add(_liveButton);

        _toolbar = new Border { Height = 40, Child = _buttons, HorizontalAlignment = HorizontalAlignment.Stretch, ZIndex = 10 };
        _buttons.HorizontalAlignment = HorizontalAlignment.Center;
        SetRow(_mediaArea, 0);
        SetRowSpan(_mediaArea, 3);
        Children.Add(_mediaArea);
        Children.Add(_toolbar);

        PointerMoved += OnPointerMovedInside;
        PointerExited += (_, _) =>
        {
            _hoverTop = _hoverBottom = false;
            _prevOverlay.Opacity = _nextOverlay.Opacity = 0;
            LayoutToolbar();
        };
        UiSettings.Instance.MediaViewer.PropertyChanged += OnSettingsChanged;
        UiSettings.Instance.Settings.PropertyChanged += OnSettingsChanged;
        _host.Changed += OnHostChanged;
        OnHostChanged();
    }

    public void Dispose()
    {
        _host.Changed -= OnHostChanged;
        UiSettings.Instance.MediaViewer.PropertyChanged -= OnSettingsChanged;
        UiSettings.Instance.Settings.PropertyChanged -= OnSettingsChanged;
        _video?.Dispose();
        _livePlayer?.Dispose();
        (_host as IDisposable)?.Dispose();
    }

    void OnSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(GeneralSettings.ViewBackground)) ApplyBackground();
        if (e.PropertyName is nameof(MediaViewerSettings.IsPinned) or nameof(MediaViewerSettings.PinnedPosition))
        {
            BuildToolbar();
            LayoutToolbar();
        }
    }

    Button RoundButton(string icon, Action click)
    {
        var b = new Button { Classes = { "round-nav" }, VerticalAlignment = VerticalAlignment.Center, Content = new Icon { Kind = icon, Width = icon == "close" ? 20 : 32, Height = icon == "close" ? 20 : 32 }, ZIndex = 5 };
        b.Click += (_, e) =>
        {
            e.Handled = true;
            click();
        };
        b.DoubleTapped += (_, e) => e.Handled = true;
        return b;
    }

    void ApplyBackground()
    {
        int index = Math.Clamp(UiSettings.Instance.Settings.ViewBackground, 0, Backgrounds.Length - 1);
        if (index == 0) Bind(BackgroundProperty, this.GetResourceObservable(_mode == MediaViewerMode.Window ? "Base300Brush" : "Base200Brush"));
        else Background = new SolidColorBrush(Backgrounds[index]);
    }

    // ---------------------------------------------------------------------------------
    // File changes
    // ---------------------------------------------------------------------------------

    void OnHostChanged()
    {
        var file = _host.File;
        if (!ReferenceEquals(file, _file) || file?.Version != _fileVersion)
        {
            if (_file is not null) _file.PropertyChanged -= OnFileChanged;
            bool sameFile = file is not null && _file?.Id == file.Id;
            _file = file;
            _fileVersion = file?.Version ?? 0;
            if (_file is not null) _file.PropertyChanged += OnFileChanged;
            if (!sameFile) ShowFile();
            else UpdateRotation();
        }
        if (_image.ZoomFit != _host.ZoomFit) _image.ZoomFit = _host.ZoomFit;
        if (_video is not null)
        {
            _video.ZoomFit = _host.ZoomFit;
            _video.IsSlideShowHost = _host.IsSlideShow;
        }
        ApplyBackground();
        BuildToolbar();
        UpdateOverlays();
        LayoutToolbar();
    }

    int _fileVersion;
    bool _builtWide;

    void OnFileChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(FileItem.Rotate)) UpdateRotation();
        if (e.PropertyName is nameof(FileItem.Version) or nameof(FileItem.File))
        {
            BuildToolbar();
            UpdateBadges();
        }
    }

    void UpdateRotation()
    {
        if (_file is null) return;
        _image.Rotate = _file.Rotate;
        if (_video is not null) _video.Rotate = _file.Rotate;
    }

    void ShowFile()
    {
        int request = ++_loadRequest;
        _error.IsVisible = false;
        StopLivePreview();
        var file = _file;
        if (file is null)
        {
            _image.SetSource(null);
            CloseVideo();
            return;
        }
        if (file.IsVideo)
        {
            _image.IsVisible = false;
            _image.SetSource(null);
            _video ??= CreateVideo();
            _video.IsVisible = true;
            _video.Rotate = file.Rotate;
            _video.ZoomFit = _host.ZoomFit;
            _video.IsSlideShowHost = _host.IsSlideShow;
            _video.Open(file.FilePath, autoPlay: _host.IsSlideShow || UiSettings.Instance.Settings.AutoPlayVideo);
            UpdateLiveButton(file);
            return;
        }
        CloseVideo();
        _image.IsVisible = true;
        _image.Rotate = file.Rotate;
        // Thumbnail placeholder at the full image size, then the decoded image.
        var logical = file.File.Width is > 0 && file.File.Height is > 0 ? new Size(file.File.Width.Value, file.File.Height.Value) : (Size?)null;
        if (file.Thumbnail is { } thumb)
        {
            if (logical is { } l && (thumb.Size.Width > thumb.Size.Height) != (l.Width > l.Height)) logical = new Size(l.Height, l.Width);
            _image.SetSource(thumb, 1, logical ?? thumb.Size);
        }
        else _image.SetSource(null);
        _ = LoadFull(file, request);
        _ = LoadFaces(file, request);
        UpdateLiveButton(file);
        ImageLoader.Instance.Prefetch(_host.NextFile);
    }

    async Task LoadFull(FileItem file, int request)
    {
        var loaded = await ImageLoader.Instance.Load(file);
        if (request != _loadRequest) return;
        if (loaded is null)
        {
            if (_image.Source is null)
            {
                _error.Text = L.Get("image_viewer.failed");
                _error.IsVisible = true;
            }
            return;
        }
        _image.SetSource(loaded.Bitmap, loaded.Orientation, keepView: true);
        ScaleChanged?.Invoke(_image.DisplayScale);
    }

    /// <summary>Face boxes of the selected person while browsing People (Image.vue faces overlay).</summary>
    async Task LoadFaces(FileItem file, int request)
    {
        _image.Faces = [];
        var settings = UiSettings.Instance;
        if (!settings.Settings.Face.Enabled || settings.Main.SidebarIndex != Sidebar.Person) return;
        PersonId? personId = LibrarySession.Current.State.Person.Id;
        if (personId is null) return;
        var faces = await Task.Run(() => { try { return Face.GetForFile(file.Id); } catch { return []; } });
        if (request != _loadRequest) return;
        var boxes = new List<Rect>();
        foreach (var face in faces.Where(f => f.PersonId == personId))
        {
            try
            {
                var bbox = System.Text.Json.Nodes.JsonNode.Parse(face.Bbox);
                double x = (double)bbox!["x"]!, y = (double)bbox["y"]!, w = (double)bbox["width"]!, h = (double)bbox["height"]!;
                boxes.Add(new Rect(x, y, w, h));
            }
            catch { }
        }
        _image.Faces = boxes;
    }

    VideoPlayer CreateVideo()
    {
        var video = new VideoPlayer();
        video.Ended += () =>
        {
            if (_host.IsSlideShow) _host.SlideShowVideoEnded();
        };
        _mediaArea.Children.Insert(1, video);
        return video;
    }

    void CloseVideo()
    {
        if (_video is null) return;
        _video.Stop();
        _video.IsVisible = false;
    }

    public void TogglePlay() => _video?.TogglePlay();
    public void ZoomIn() => _image.ZoomIn();
    public void ZoomOut() => _image.ZoomOut();

    // ---------------------------------------------------------------------------------
    // Live / motion photos
    // ---------------------------------------------------------------------------------

    void UpdateLiveButton(FileItem file)
    {
        var subtype = file.File.MediaSubtype;
        bool live = subtype is "live_photo" or "motion_photo" && file.IsImage;
        _liveButton.IsVisible = live;
        if (!live) return;
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        content.Children.Add(new Icon { Kind = "live-photo", Width = 16, Height = 16 });
        content.Children.Add(new TextBlock { Text = L.Get(subtype == "live_photo" ? "image_viewer.live" : "image_viewer.motion").ToUpperInvariant(), FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        _liveButton.Content = content;
    }

    async Task StartLivePreview()
    {
        if (_file is not { } file) return;
        string? path = await Task.Run(() => { try { return FileOperations.PrepareMotionPhotoVideo(file.Id); } catch { return null; } });
        if (path is null || !_liveButton.IsPointerOver || !ReferenceEquals(file, _file)) return;
        if (_livePlayer is null)
        {
            _livePlayer = new VideoPlayer { ShowControlBar = false, IsHitTestVisible = false };
            _mediaArea.Children.Insert(1, _livePlayer);
        }
        _livePlayer.IsVisible = true;
        _livePlayer.Rotate = file.Rotate;
        _livePlayer.Open(path, autoPlay: true);
        _image.Opacity = 0;
    }

    void StopLivePreview()
    {
        _image.Opacity = 1;
        if (_livePlayer is null) return;
        _livePlayer.Stop();
        _livePlayer.IsVisible = false;
    }

    // ---------------------------------------------------------------------------------
    // Toolbar
    // ---------------------------------------------------------------------------------

    bool IsPinned => _mode == MediaViewerMode.Window || UiSettings.Instance.MediaViewer.IsPinned;

    void LayoutToolbar()
    {
        var settings = UiSettings.Instance.MediaViewer;
        if (IsPinned)
        {
            bool bottom = _mode != MediaViewerMode.Window && settings.PinnedPosition == "bottom";
            SetRow(_toolbar, bottom ? 2 : 0);
            // In the viewer window the toolbar shares the title bar, which stays draggable around it.
            _toolbar.HorizontalAlignment = _mode == MediaViewerMode.Window ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            _toolbar.VerticalAlignment = VerticalAlignment.Stretch;
            _toolbar.Margin = default;
            _toolbar.Padding = default;
            _toolbar.CornerRadius = default;
            _toolbar.Background = null;
            _toolbar.Opacity = 1;
            _toolbar.IsHitTestVisible = true;
            SetRow(_mediaArea, bottom ? 0 : 1);
            SetRowSpan(_mediaArea, 2);
        }
        else
        {
            bool bottom = _toolbarPosition == "bottom";
            SetRow(_mediaArea, 0);
            SetRowSpan(_mediaArea, 3);
            SetRow(_toolbar, bottom ? 2 : 0);
            _toolbar.HorizontalAlignment = HorizontalAlignment.Center;
            _toolbar.Margin = bottom ? new Thickness(0, 0, 0, _file?.IsVideo == true ? 64 : 16) : new Thickness(0, 16, 0, 0);
            _toolbar.Padding = new Thickness(8, 0);
            _toolbar.CornerRadius = new CornerRadius(8);
            _toolbar.Bind(Border.BackgroundProperty, _toolbar.GetResourceObservable("Base100_50Brush"));
            bool visible = _menuOpen || (bottom ? _hoverBottom : _hoverTop);
            _toolbar.Opacity = visible ? 1 : 0;
            _toolbar.IsHitTestVisible = visible;
        }
        _closeOverlay.IsVisible = _mode == MediaViewerMode.QuickView && !IsPinned;
    }

    void OnPointerMovedInside(object? sender, PointerEventArgs e)
    {
        var p = e.GetPosition(this);
        double h = Bounds.Height, w = Bounds.Width;
        if (!IsPinned) _toolbarPosition = p.Y < h * 0.5 ? "top" : "bottom";
        _hoverTop = p.Y < 80;
        _hoverBottom = p.Y > h - 80;
        LayoutToolbar();
        if (_mode != MediaViewerMode.Filmstrip && !_host.IsSlideShow)
        {
            _prevOverlay.Opacity = p.X < w * 0.2 ? (_host.Index > 0 ? 1 : 0.3) : 0;
            _nextOverlay.Opacity = p.X > w * 0.8 ? (_host.Index < _host.Count - 1 ? 1 : 0.3) : 0;
        }
    }

    void UpdateOverlays()
    {
        _prevOverlay.IsVisible = _nextOverlay.IsVisible = !_host.IsSlideShow;
        UpdateBadges();
    }

    void UpdateBadges()
    {
        _badges.Children.Clear();
        if (_mode != MediaViewerMode.QuickView || _file is null) return;
        var f = _file.File;
        var icons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        if (f.IsFavorite == true) icons.Children.Add(BadgeIcon("heart-fill", "ErrorBrush"));
        int rating = f.Rating ?? 0;
        for (int i = 0; i < rating; i++) icons.Children.Add(BadgeIcon("star-filled", "WarningBrush"));
        if (f.CullingFlag == 1) icons.Children.Add(BadgeIcon("flag-fill", "PrimaryBrush"));
        if (f.CullingFlag == 2) icons.Children.Add(BadgeIcon("flag-off", "ErrorBrush"));
        if (icons.Children.Count > 0) _badges.Children.Add(new Border { Classes = { "thumb-badge" }, Child = icons });
    }

    Icon BadgeIcon(string kind, string brush)
    {
        var icon = new Icon { Kind = kind, Width = 14, Height = 14 };
        icon.Bind(Icon.ForegroundProperty, icon.GetResourceObservable(brush));
        return icon;
    }

    IconButton Tool(string icon, string tooltip, Action click, bool enabled = true, bool selected = false, string? shortcut = null, double rotation = 0)
    {
        var b = new IconButton { Icon = icon, Tooltip = tooltip, IsEnabled = enabled, IsSelected = selected, Shortcut = shortcut, IconRotation = rotation };
        b.Click += (_, e) =>
        {
            e.Handled = true;
            click();
        };
        return b;
    }

    IconButton MenuTool(string icon, string tooltip, Func<IReadOnlyList<MenuSpec>> menu, bool enabled, bool selected)
    {
        var b = new IconButton { Icon = icon, Tooltip = tooltip, IsEnabled = enabled, IsSelected = selected };
        b.Click += (_, e) =>
        {
            e.Handled = true;
            var flyout = Menus.Show(b, menu());
            _menuOpen = true;
            flyout.Closed += (_, _) =>
            {
                _menuOpen = false;
                LayoutToolbar();
            };
        };
        return b;
    }

    static Icon Separator() => new() { Kind = "separator", Width = 18, Height = 18, Opacity = 0.3 };

    void BuildToolbar()
    {
        _buttons.Children.Clear();
        var f = _file?.File;
        bool has = _file is not null && _host.Index >= 0;
        bool slide = _host.IsSlideShow;
        bool interact = has && !slide;
        string S(string id) => Shortcuts.Label(id);

        _buttons.Children.Add(Tool("nav-prev", L.Get("image_viewer.toolbar.prev"), () => _host.Navigate(false), interact && _host.Index > 0));
        _buttons.Children.Add(Tool("nav-next", L.Get("image_viewer.toolbar.next"), () => _host.Navigate(true), interact && _host.Index < _host.Count - 1));
        _buttons.Children.Add(Tool(slide ? "pause" : "play", L.Get(slide ? "image_viewer.toolbar.pause" : "image_viewer.toolbar.slide_show"), _host.ToggleSlideShow, has, slide, S("slideshow.toggle")));
        if (slide)
        {
            int seconds = Fmt.SlideShowIntervalSeconds(UiSettings.Instance.Settings.SlideShowInterval);
            var interval = new Button { Classes = { "sidebar", "compact" }, Margin = new Thickness(0), Padding = new Thickness(6, 0), MinHeight = 28, Content = $"{seconds}s" };
            interval.Click += (_, _) =>
            {
                var items = Enumerable.Range(0, 6).Select(i => new MenuSpec($"{Fmt.SlideShowIntervalSeconds(i)}s", () => UiSettings.Instance.Settings.SlideShowInterval = i)
                    { Icon = UiSettings.Instance.Settings.SlideShowInterval == i ? "dot" : null }).ToList();
                Menus.Show(interval, items);
            };
            _buttons.Children.Add(interval);
        }
        bool isImage = _file is { IsImage: true };
        _buttons.Children.Add(Tool("zoom-out", L.Get("image_viewer.toolbar.zoom_out"), _image.ZoomOut, interact && isImage && _image.Scale > ZoomImage.MinScale, false, S("view.zoomOut")));
        _buttons.Children.Add(Tool("zoom-in", L.Get("image_viewer.toolbar.zoom_in"), _image.ZoomIn, interact && isImage && _image.Scale < ZoomImage.MaxScale, false, S("view.zoomIn")));
        bool fit = _host.ZoomFit;
        _buttons.Children.Add(Tool(fit ? "zoom-actual" : "zoom-fit", L.Get(fit ? "image_viewer.toolbar.zoom_actual" : "image_viewer.toolbar.zoom_fit"),
            () => _host.ZoomFit = !_host.ZoomFit, interact, false, S("view.zoomFit")));

        _builtWide = Bounds.Width > 600;
        if (_builtWide)
        {
            _buttons.Children.Add(Separator());
            bool fav = f?.IsFavorite == true;
            _buttons.Children.Add(Tool(fav ? "heart-fill" : "heart", L.Get(fav ? "menu.meta.unfavorite" : "menu.meta.favorite"), () => _host.RunAction("favorite"), interact, fav && !slide, S("meta.favorite")));
            int rating = f?.Rating ?? 0;
            _buttons.Children.Add(MenuTool(rating > 0 ? "star-filled" : "star", L.Get("rating.title"), RatingMenu, interact, rating > 0 && !slide));
            int culling = f?.CullingFlag ?? 0;
            _buttons.Children.Add(MenuTool(culling == 1 ? "flag-fill" : culling == 2 ? "flag-off" : "flag", L.Get("culling.title"), CullingMenu, interact, culling > 0 && !slide));
            _buttons.Children.Add(Tool("tag", L.Get("menu.meta.tag"), () => _host.RunAction("tag"), interact, f?.HasTags == true && !slide, S("meta.tag")));
            _buttons.Children.Add(Tool("bookmark", L.Get("menu.meta.collection"), () => _host.RunAction("add-to-collection"), interact, f?.HasCollections == true && !slide, S("meta.collection")));
            _buttons.Children.Add(Tool("comment", L.Get("menu.meta.comment"), () => _host.RunAction("comment"), interact, !string.IsNullOrEmpty(f?.Comments) && !slide, S("meta.comment")));
            int rotate = _file?.Rotate ?? 0;
            _buttons.Children.Add(Tool("rotate-right", L.Get("menu.meta.rotate"), () => _host.RunAction("rotate"), interact, rotate % 360 != 0 && !slide, S("meta.rotate"), rotate));
        }
        if (_mode != MediaViewerMode.Window)
        {
            _buttons.Children.Add(MenuTool("more", "", _host.FileMenu, interact, false));
            _buttons.Children.Add(Separator());
            var settings = UiSettings.Instance.MediaViewer;
            _buttons.Children.Add(Tool(settings.IsPinned ? "pin-filled" : "pin", L.Get(settings.IsPinned ? "image_viewer.toolbar.unpin" : "image_viewer.toolbar.pin"), TogglePin, has));
            if (_mode == MediaViewerMode.QuickView && settings.IsPinned)
                _buttons.Children.Add(Tool("close", L.Get("image_viewer.toolbar.close"), _host.Close));
        }
    }

    void TogglePin()
    {
        var s = UiSettings.Instance.MediaViewer;
        if (!s.IsPinned) s.PinnedPosition = _toolbarPosition;
        else _toolbarPosition = s.PinnedPosition == "bottom" ? "bottom" : "top";
        s.IsPinned = !s.IsPinned;
    }

    IReadOnlyList<MenuSpec> RatingMenu()
    {
        int rating = _file?.File.Rating ?? 0;
        var items = new List<MenuSpec>
        {
            new(L.Get("rating.clear_rating"), () => _host.RunAction("rating-0")) { Icon = "star", Shortcut = Shortcuts.Label("meta.rating.clear") },
            MenuSpec.Separator,
        };
        string[] ids = ["one", "two", "three", "four", "five"];
        for (int r = 5; r >= 1; r--)
        {
            int value = r;
            items.Add(new MenuSpec(L.Get(ViewModels.ContentViewModel.RatingKey(value)), () => _host.RunAction($"rating-{value}"))
                { Icon = rating == value ? "star-filled" : "star", Shortcut = Shortcuts.Label($"meta.rating.{ids[value - 1]}") });
        }
        return items;
    }

    IReadOnlyList<MenuSpec> CullingMenu()
    {
        int culling = _file?.File.CullingFlag ?? 0;
        return
        [
            new(L.Get("culling.picks"), () => _host.RunAction("culling-pick")) { Icon = culling == 1 ? "flag-fill" : "flag", Shortcut = Shortcuts.Label("meta.culling.pick") },
            new(L.Get("culling.rejected"), () => _host.RunAction("culling-reject")) { Icon = culling == 2 ? "flag-fill" : "flag-off", Shortcut = Shortcuts.Label("meta.culling.reject") },
            new(L.Get("culling.unreviewed"), () => _host.RunAction("culling-unreviewed")) { Icon = culling == 0 ? "flag-fill" : "flag", Shortcut = Shortcuts.Label("meta.culling.unreviewed") },
        ];
    }

    IReadOnlyList<MenuSpec> BackgroundMenu()
    {
        var labels = L.Array("settings.image_view.view_background_options");
        int selected = UiSettings.Instance.Settings.ViewBackground;
        var items = new List<MenuSpec>
        {
            new(L.Get("settings.shortcuts.actions.cycle_background"), () => UiSettings.Instance.Settings.ViewBackground = (selected + 1) % 6)
                { Icon = "palette", Shortcut = Shortcuts.Label("view.cycleBackground") },
            MenuSpec.Separator,
        };
        for (int i = 0; i < 6; i++)
        {
            int value = i;
            items.Add(new MenuSpec(labels.ElementAtOrDefault(i) ?? i.ToString(), () => UiSettings.Instance.Settings.ViewBackground = value)
                { Checked = selected == value, Shortcut = Shortcuts.Label(Shortcuts.ViewBackgroundActions[value]) });
        }
        return items;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        // The extra metadata buttons depend on the width.
        if (_builtWide != e.NewSize.Width > 600) Dispatcher.UIThread.Post(BuildToolbar);
    }
}
