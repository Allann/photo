using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Models;
using Photo.Desktop.Services;
using Photo.Desktop.ViewModels;

namespace Photo.Desktop.Views.Panels;

/// <summary>Right-side file information panel (FileInfo.vue): preview / histogram, general info, marks, metadata, map.</summary>
public sealed class FileInfoPanel : Border, IDisposable
{
    static Loc L => Loc.Instance;
    static InfoPanelSettings Settings => UiSettings.Instance.InfoPanel;
    static readonly double[] PreviewScales = [1.5, 1.25, 1, 0.75, 0.5];

    readonly ContentViewModel _vm;
    readonly StackPanel _content = new();
    readonly ScrollViewer _scroll;
    FileItem? _file;
    int _request;
    List<ATag> _tags = [];
    List<AFileCollection> _collections = [];
    List<(PersonId Id, string Name, Bitmap? Thumb)> _persons = [];
    Album? _album;
    Bitmap? _albumCover;

    public FileInfoPanel(ContentViewModel vm)
    {
        _vm = vm;
        CornerRadius = new CornerRadius(8);
        this.Bind(BackgroundProperty, this.GetResourceObservable("Base200Brush"));
        var title = new TextBlock { Text = L.Get("file_info.title"), FontSize = 13, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0) };
        title.Bind(TextBlock.ForegroundProperty, title.GetResourceObservable("PrimaryBrush"));
        title.Opacity = 0.7;
        var close = new IconButton { Icon = "close", Size = IconButtonSize.Small, Tooltip = L.Get("msgbox.close") };
        close.Click += (_, _) => UiSettings.Instance.RightPanel.Show = false;
        var header = new DockPanel { Margin = new Thickness(8, 8, 8, 8) };
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        header.Children.Add(title);
        _scroll = new ScrollViewer { Content = _content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(8, 0, 8, 8) };
        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        root.Children.Add(_scroll);
        Child = root;

        vm.SelectedFileChanged += OnSelectedFileChanged;
        vm.FileMetaChanged += OnFileMetaChanged;
        Settings.PropertyChanged += OnSettingsChanged;
        OnSelectedFileChanged(vm.SelectedFile);
    }

    public void Dispose()
    {
        _vm.SelectedFileChanged -= OnSelectedFileChanged;
        _vm.FileMetaChanged -= OnFileMetaChanged;
        Settings.PropertyChanged -= OnSettingsChanged;
        if (_file is not null) _file.PropertyChanged -= OnFileChanged;
    }

    void OnSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Render();

    void OnFileMetaChanged(FileItem item)
    {
        if (ReferenceEquals(item, _file)) Render();
    }

    void OnFileChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(FileItem.Thumbnail) or nameof(FileItem.Version)) Render();
    }

    void OnSelectedFileChanged(FileItem? file)
    {
        if (_file is not null) _file.PropertyChanged -= OnFileChanged;
        _file = file;
        if (_file is not null) _file.PropertyChanged += OnFileChanged;
        _tags = [];
        _collections = [];
        _persons = [];
        Render();
        _ = LoadExtras();
    }

    async Task LoadExtras()
    {
        int request = ++_request;
        var file = _file;
        if (file is null) return;
        var id = file.Id;
        AlbumId? albumId = file.File.AlbumId;
        bool faces = UiSettings.Instance.Settings.Face.Enabled;
        var (tags, collections, album, faceList) = await Task.Run(() =>
        {
            List<ATag> t = [];
            List<AFileCollection> c = [];
            Album? a = null;
            List<Face> f = [];
            try { if (file.File.HasTags == true) t = ATag.GetTagsForFile(id); } catch { }
            try { c = ACollection.ForFile(id); } catch { }
            try { if (albumId is { } aid) a = LibraryOperations.GetAlbum(aid); } catch { }
            try { if (faces) f = Face.GetForFile(id); } catch { }
            return (t, c, a, f);
        });
        if (request != _request) return;
        _tags = tags;
        _collections = collections;
        if (_album?.Id != album?.Id)
        {
            _album = album;
            _albumCover = album?.CoverFileId is { } cover ? await ThumbnailLoader.Instance.LoadAsync(cover) : null;
            if (request != _request) return;
        }
        var persons = new List<(PersonId, string, Bitmap?)>();
        foreach (var face in faceList.Where(f => f.PersonId is not null).DistinctBy(f => f.PersonId))
        {
            PersonId personId = face.PersonId!.Value;
            var thumb = await Task.Run(() => { try { return Person.GetThumbnail(personId); } catch { return null; } });
            persons.Add((personId, face.PersonName ?? personId.ToString(), Decode(thumb)));
        }
        if (request != _request) return;
        _persons = persons;
        Render();
    }

    static Bitmap? Decode(string? base64)
    {
        if (string.IsNullOrEmpty(base64)) return null;
        try
        {
            using var ms = new MemoryStream(Convert.FromBase64String(base64));
            return new Bitmap(ms);
        }
        catch { return null; }
    }

    // ---------------------------------------------------------------------------------
    // Rendering
    // ---------------------------------------------------------------------------------

    void Render()
    {
        _content.Children.Clear();
        if (_file is null)
        {
            var empty = new StackPanel { Spacing = 8, Margin = new Thickness(16, 64), HorizontalAlignment = HorizontalAlignment.Center };
            empty.Children.Add(new Icon { Kind = "file", Width = 32, Height = 32, Opacity = 0.3 });
            empty.Children.Add(new TextBlock { Text = L.Get("file_info.empty_title"), FontSize = 12, FontWeight = FontWeight.Medium, Opacity = 0.3, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
            empty.Children.Add(new TextBlock { Text = L.Get("file_info.empty_desc"), FontSize = 12, Opacity = 0.3, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 260 });
            _content.Children.Add(empty);
            return;
        }
        var f = _file.File;
        _content.Children.Add(Section(L.Get("file_info.preview"), Settings.ShowPreview, v => Settings.ShowPreview = v, PreviewBody, PreviewTabs()));
        _content.Children.Add(Section(L.Get("file_info.general"), Settings.ShowBasicInfo, v => Settings.ShowBasicInfo = v, GeneralBody));
        _content.Children.Add(Section(L.Get("file_info.metadata"), Settings.ShowMetadata, v => Settings.ShowMetadata = v, MetadataBody));
        if (f.GpsLocation is { IsNullIsland: false } position)
            _content.Children.Add(Section(L.Get("file_info.map"), Settings.ShowMap, v => Settings.ShowMap = v,
                () => new Border { Height = 280, CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = MapViewFactory?.Invoke(position, f.GeoName ?? f.Name) }));
    }

    /// <summary>Creates the small location map (set once the map control is available).</summary>
    public static Func<GeoPoint, string, Control?>? MapViewFactory { get; set; }

    Control Section(string title, bool expanded, Action<bool> setExpanded, Func<Control> body, Control? right = null)
    {
        var chevron = new Icon { Kind = "arrow-right", Width = 12, Height = 12, RenderTransformOrigin = RelativePoint.Center, RenderTransform = new RotateTransform(expanded ? 90 : 0) };
        var text = new TextBlock { Text = title.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeight.Bold, LetterSpacing = 0.5, Opacity = 0.3, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 4) };
        var head = new DockPanel { Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand) };
        if (right is not null && expanded)
        {
            DockPanel.SetDock(right, Dock.Right);
            head.Children.Add(right);
        }
        var left = new StackPanel { Orientation = Orientation.Horizontal };
        left.Children.Add(chevron);
        left.Children.Add(text);
        head.Children.Add(left);
        head.PointerPressed += (_, e) =>
        {
            if (e.Source is Visual v && right is not null && (v == right || global::Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(right, v))) return;
            setExpanded(!expanded);
        };
        var stack = new StackPanel { Spacing = 12, Margin = new Thickness(4, 12) };
        stack.Children.Add(head);
        if (expanded) stack.Children.Add(body());
        var border = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = stack };
        border.Bind(Border.BorderBrushProperty, border.GetResourceObservable("BaseContent5Brush"));
        return border;
    }

    bool CanShowHistogram => _file is { IsImage: true } && _file.Thumbnail is not null;
    bool IsHistogram => CanShowHistogram && Settings.PreviewMode == "histogram";

    Control PreviewTabs()
    {
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        Button Tab(string key, string mode)
        {
            var b = new Button { Classes = { "tab" }, Content = L.Get(key), MinHeight = 22, FontSize = 11 };
            b.Classes.Set("active", (mode == "histogram") == IsHistogram);
            b.Click += (_, e) =>
            {
                e.Handled = true;
                Settings.PreviewMode = mode;
            };
            return b;
        }
        tabs.Children.Add(Tab("file_info.thumbnail", "thumbnail"));
        if (CanShowHistogram) tabs.Children.Add(Tab("file_info.histogram", "histogram"));
        return tabs;
    }

    Control PreviewBody()
    {
        if (IsHistogram)
        {
            var box = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(12), Child = new HistogramView(_file!.Thumbnail!) };
            box.Bind(Border.BackgroundProperty, box.GetResourceObservable("Base300_30Brush"));
            box.Bind(Border.BorderBrushProperty, box.GetResourceObservable("BaseContent5Brush"));
            return box;
        }
        double scale = PreviewScales.Contains(Settings.PreviewScale) ? Settings.PreviewScale : 1;
        var panel = new Panel();
        var frame = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), ClipToBounds = true, Cursor = new Cursor(StandardCursorType.Hand) };
        frame.Bind(Border.BorderBrushProperty, frame.GetResourceObservable("BaseContent5Brush"));
        frame.Bind(Border.BackgroundProperty, frame.GetResourceObservable("BaseContent5Brush"));
        frame.SizeChanged += (_, e) => frame.Height = Math.Round(e.NewSize.Width * 0.75 * scale);
        Control image = _file!.Thumbnail is { } thumb
            ? new Image { Source = thumb, Stretch = Stretch.Uniform, RenderTransformOrigin = RelativePoint.Center, RenderTransform = _file.Rotate % 360 != 0 ? new RotateTransform(_file.Rotate) : null }
            : new Icon { Kind = _file.IsVideo ? "video" : "photo", Width = 40, Height = 40, Opacity = 0.3 };
        frame.Child = image;
        frame.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(frame).Properties.IsLeftButtonPressed) _ = _vm.RunAction("open", _vm.SelectedIndex);
        };
        panel.Children.Add(frame);

        var zoom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8), Opacity = 0 };
        var zoomBg = new Border { CornerRadius = new CornerRadius(8), Child = zoom, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8) };
        zoomBg.Bind(Border.BackgroundProperty, zoomBg.GetResourceObservable("Base100_50Brush"));
        zoom.Margin = new Thickness(0);
        zoom.Opacity = 1;
        int index = Array.IndexOf(PreviewScales, scale);
        var zoomOut = new IconButton { Icon = "zoom-out", Tooltip = L.Get("map.zoom_out"), IsEnabled = index < PreviewScales.Length - 1 };
        zoomOut.Click += (_, _) => Settings.PreviewScale = PreviewScales[Math.Min(PreviewScales.Length - 1, index + 1)];
        var zoomIn = new IconButton { Icon = "zoom-in", Tooltip = L.Get("map.zoom_in"), IsEnabled = index > 0 };
        zoomIn.Click += (_, _) => Settings.PreviewScale = PreviewScales[Math.Max(0, index - 1)];
        zoom.Children.Add(zoomOut);
        zoom.Children.Add(zoomIn);
        zoomBg.IsVisible = false;
        panel.PointerEntered += (_, _) => zoomBg.IsVisible = true;
        panel.PointerExited += (_, _) => zoomBg.IsVisible = false;
        panel.Children.Add(zoomBg);
        return panel;
    }

    Grid _grid = new();

    void Row(string label, Control value, bool top = false)
    {
        int row = _grid.RowDefinitions.Count;
        _grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var l = new TextBlock { Text = label, FontSize = 11, Opacity = 0.45, TextWrapping = TextWrapping.Wrap, VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Center, Margin = new Thickness(0, top ? 4 : 0, 0, 0), MinHeight = 24, Padding = new Thickness(0, top ? 0 : 4, 0, 0) };
        Grid.SetRow(l, row);
        Grid.SetRow(value, row);
        Grid.SetColumn(value, 1);
        value.Margin = new Thickness(0, 2);
        _grid.Children.Add(l);
        _grid.Children.Add(value);
    }

    void Row(string label, string? text, Action? click = null)
    {
        var t = Value(text ?? "");
        if (click is not null && !string.IsNullOrEmpty(text))
        {
            t.Cursor = new Cursor(StandardCursorType.Hand);
            t.PointerPressed += (_, _) => click();
            t.PointerEntered += (_, _) => t.Bind(TextBlock.ForegroundProperty, t.GetResourceObservable("PrimaryBrush"));
            t.PointerExited += (_, _) => t.ClearValue(TextBlock.ForegroundProperty);
        }
        Row(label, t);
    }

    static TextBlock Value(string text) => new() { Text = text, FontSize = 12, Opacity = 0.8, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

    Grid NewGrid() => _grid = new Grid { ColumnDefinitions = new ColumnDefinitions("84,*"), ColumnSpacing = 16, Margin = new Thickness(16, 0, 0, 0) };

    Control GeneralBody()
    {
        var file = _file!;
        var f = file.File;
        var grid = NewGrid();

        // Name: double-click renames.
        var name = Value(f.Name);
        name.FontWeight = FontWeight.Medium;
        name.DoubleTapped += (_, _) => _ = _vm.Rename();
        Row(L.Get("file_info.name"), name);

        // Folder breadcrumb.
        var folderPath = Fmt.FolderPath(f.FilePath ?? "");
        var crumbs = new WrapPanel { Orientation = Orientation.Horizontal };
        crumbs.Children.Add(new Icon { Kind = "folder", Width = 14, Height = 14, Margin = new Thickness(0, 0, 4, 0), Opacity = 0.6 });
        var items = Fmt.FolderBreadcrumbs(folderPath, _album?.Path ?? "", _album?.Name ?? "");
        for (int i = 0; i < items.Count; i++)
        {
            var (label, path) = items[i];
            if (i > 0) crumbs.Children.Add(new TextBlock { Text = "›", Opacity = 0.4, Margin = new Thickness(3, 0), FontSize = 12 });
            var link = Value(label);
            link.TextWrapping = TextWrapping.NoWrap;
            link.Cursor = new Cursor(StandardCursorType.Hand);
            link.PointerPressed += (_, _) => _ = _vm.EnterAlbumPreview(file, path);
            crumbs.Children.Add(link);
        }
        Row(L.Get("file_info.folder"), crumbs);

        // Album.
        var album = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var cover = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), ClipToBounds = true };
        cover.Bind(Border.BackgroundProperty, cover.GetResourceObservable("Base300Brush"));
        cover.Child = _albumCover is not null ? new Image { Source = _albumCover, Stretch = Stretch.UniformToFill } : new Icon { Kind = "folder", Width = 14, Height = 14, Opacity = 0.3 };
        album.Children.Add(cover);
        var albumName = Value(f.AlbumName ?? _album?.Name ?? "");
        albumName.FontWeight = FontWeight.Medium;
        album.Children.Add(albumName);
        Row(L.Get("file_info.album_name"), album);

        Row(L.Get("file_info.size"), Fmt.FileSize(f.Size));
        Row(L.Get("file_info.dimension"), Fmt.Dimension(f.Width, f.Height, true));
        if (file.IsVideo) Row(L.Get("file_info.duration"), Fmt.Duration(f.Duration ?? TimeSpan.Zero));
        Row(L.Get("file_info.created_at"), Fmt.Timestamp(f.CreatedAt, L.Get("format.date_time")));
        Row(L.Get("file_info.modified_at"), Fmt.Timestamp(f.ModifiedAt, L.Get("format.date_time")));
        if (f.LastScanTime is { } scan)
        {
            var t = Value(Fmt.RelativeTime(scan.At));
            t.Opacity = 0.4;
            t.FontSize = 11;
            Row(L.Get("file_info.last_scan_time"), t);
        }

        var marks = new FavoriteRatingControl();
        marks.Set(f.IsFavorite == true, f.Rating ?? 0, f.CullingFlag ?? 0);
        marks.FavoriteClicked += v => { _ = _vm.ToggleFavorite(); };
        marks.RatingClicked += r => { _ = _vm.SetRating(r); };
        marks.CullingClicked += c => { _ = _vm.SetCulling(c); };
        Row(L.Get("file_info.marks"), marks);

        if (_tags.Count > 0)
        {
            var wrap = new WrapPanel { Cursor = new Cursor(StandardCursorType.Hand) };
            foreach (var tag in _tags)
            {
                var badge = new Border { Padding = new Thickness(8, 1), Margin = new Thickness(0, 0, 4, 4), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Child = new TextBlock { Text = tag.Name, FontSize = 11, FontWeight = FontWeight.Medium, Opacity = 0.75 } };
                badge.Bind(Border.BorderBrushProperty, badge.GetResourceObservable("BaseContent20Brush"));
                badge.Bind(Border.BackgroundProperty, badge.GetResourceObservable("BaseContent5Brush"));
                ToolTip.SetTip(badge, tag.GroupName);
                wrap.Children.Add(badge);
            }
            wrap.PointerPressed += (_, _) => _ = _vm.EditTags();
            Row(L.Get("file_info.tags"), wrap);
        }
        if (_collections.Count > 0)
        {
            var wrap = new WrapPanel();
            foreach (var c in _collections)
            {
                var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 0, 12, 4), Cursor = new Cursor(StandardCursorType.Hand), Background = Brushes.Transparent };
                item.Children.Add(new Icon { Kind = "bookmark", Width = 14, Height = 14, Opacity = 0.7 });
                item.Children.Add(Value(c.Name));
                item.PointerPressed += (_, _) => _ = _vm.AddToCollection();
                wrap.Children.Add(item);
            }
            Row(L.Get("collection.title"), wrap);
        }
        if (!string.IsNullOrEmpty(f.Comments))
        {
            var comment = Value(f.Comments);
            comment.Cursor = new Cursor(StandardCursorType.Hand);
            comment.LineHeight = 20;
            comment.PointerPressed += (_, _) => _ = _vm.EditComment();
            Row(L.Get("file_info.comment"), comment, top: true);
        }
        int rotate = ((file.Rotate % 360) + 360) % 360;
        if (rotate != 0)
        {
            var r = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            r.Children.Add(Value($"{rotate}°"));
            var btn = new IconButton { Icon = "rotate-right", Size = IconButtonSize.Small, Tooltip = L.Get("menu.meta.rotate") };
            btn.Click += (_, _) => _ = _vm.Rotate(90);
            r.Children.Add(btn);
            Row(L.Get("menu.meta.rotate"), r);
        }
        if (UiSettings.Instance.Settings.Face.Enabled && _persons.Count > 0)
        {
            var wrap = new WrapPanel();
            foreach (var (id, personName, thumb) in _persons)
            {
                var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 12, 4), Cursor = new Cursor(StandardCursorType.Hand), Background = Brushes.Transparent };
                var avatar = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), ClipToBounds = true };
                avatar.Bind(Border.BackgroundProperty, avatar.GetResourceObservable("Base300Brush"));
                avatar.Child = thumb is not null ? new Image { Source = thumb, Stretch = Stretch.UniformToFill } : new Icon { Kind = "user", Width = 14, Height = 14, Opacity = 0.3 };
                item.Children.Add(avatar);
                item.Children.Add(Value(personName));
                PersonId personId = id;
                string label = personName;
                item.PointerPressed += (_, _) => _ = _vm.EnterPersonTempView(personId, label);
                wrap.Children.Add(item);
            }
            Row(L.Get("sidebar.people"), wrap);
        }
        return grid;
    }

    Control MetadataBody()
    {
        var f = _file!.File;
        var grid = NewGrid();
        bool hasCamera = !string.IsNullOrEmpty(f.EMake) || !string.IsNullOrEmpty(f.EModel);
        Row(L.Get("file_info.camera"), Fmt.CameraInfo(f.EMake, f.EModel), hasCamera ? () =>
        {
            string make = f.EMake ?? "", model = f.EModel ?? "";
            _ = _vm.EnterMetadataView("camera", string.Join(' ', new[] { make, model }.Where(s => s.Length > 0)), p =>
            {
                p.Make = make;
                p.Model = model;
            });
        } : null);
        Row(L.Get("file_info.lens"), f.ELensModel, !string.IsNullOrEmpty(f.ELensModel) || !string.IsNullOrEmpty(f.ELensMake) ? () =>
        {
            string make = f.ELensMake ?? "", model = f.ELensModel ?? "";
            _ = _vm.EnterMetadataView("lens", model.Length > 0 ? model : make, p =>
            {
                p.LensMake = make;
                p.LensModel = model;
            });
        } : null);
        Row(L.Get("file_info.capture_settings"), Fmt.CaptureSettings(f.EFocalLength, f.EExposureTime, f.EFNumber, f.EIsoSpeed, f.EExposureBias));
        Row(L.Get("file_info.software"), f.ESoftware);
        Row(L.Get("file_info.taken_by"), f.EArtist);
        Row(L.Get("file_info.copyright"), f.ECopyright);
        Row(L.Get("file_info.taken_at"), f.EDateTime);
        if (!string.IsNullOrEmpty(f.EFlash)) Row(L.Get("file_info.flash"), f.EFlash);
        var description = Value(f.EDescription ?? "");
        description.LineHeight = 20;
        Row(L.Get("file_info.description"), description, top: true);
        var geo = string.Join(", ", new[] { f.GeoName, f.GeoAdmin2, f.GeoAdmin1, string.IsNullOrEmpty(f.GeoCc) ? null : Fmt.CountryName(f.GeoCc) }
            .Where(s => !string.IsNullOrEmpty(s)));
        bool hasLocation = !string.IsNullOrEmpty(f.GeoAdmin1) || !string.IsNullOrEmpty(f.GeoName);
        Row(L.Get("file_info.geo_location"), geo, hasLocation ? () =>
        {
            string admin1 = f.GeoAdmin1 ?? "", name = f.GeoName ?? "";
            var title = string.Join(", ", new[] { f.GeoName, f.GeoAdmin1, f.GeoCc }.Where(s => !string.IsNullOrEmpty(s)));
            _ = _vm.EnterMetadataView("location", title, p =>
            {
                p.LocationAdmin1 = admin1;
                p.LocationName = name;
            });
        } : null);
        if (f.GpsLocation is { IsNullIsland: false } position)
        {
            Row(L.Get("file_info.gps_latitude"), position.Latitude.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture));
            Row(L.Get("file_info.gps_longitude"), position.Longitude.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture));
        }
        if (f.GpsAltitude is { } alt) Row(L.Get("file_info.gps_altitude"), alt.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " m");
        if (!(_file.IsImage || f.FileType == 3)) return grid;
        var container = new StackPanel { Spacing = 8 };
        container.Children.Add(grid);
        container.Children.Add(MoreMetadata());
        return container;
    }

    // ---------------------------------------------------------------------------------
    // "Show all": the file's remaining EXIF tags, read on demand
    // ---------------------------------------------------------------------------------

    (FileId Id, int Version)? _moreMetaKey;
    List<Photo.Library.Media.ExifEntry>? _moreMeta;

    Control MoreMetadata()
    {
        var stack = new StackPanel { Spacing = 4 };
        if (Settings.ShowAllMetadata)
        {
            var file = _file!;
            var key = (file.Id, file.Version);
            if (_moreMetaKey != key)
            {
                _moreMetaKey = key;
                _moreMeta = null;
                if (file.File.FilePath is { } path) _ = LoadMoreMetadata(file, key, path);
            }
            if (_moreMeta is null) stack.Children.Add(Note("…"));
            else if (_moreMeta.Count == 0) stack.Children.Add(Note(L.Get("file_info.no_metadata")));
            else
            {
                foreach (var group in _moreMeta.GroupBy(e => e.Group))
                {
                    stack.Children.Add(new TextBlock { Text = group.Key, FontSize = 11, FontWeight = FontWeight.SemiBold, Opacity = 0.35, Margin = new Thickness(16, 4, 0, 0) });
                    var grid = NewGrid();
                    foreach (var e in group) Row(e.Name, e.Value);
                    stack.Children.Add(grid);
                }
            }
        }
        stack.Children.Add(Link(L.Get(Settings.ShowAllMetadata ? "file_info.show_less" : "file_info.show_all"),
            () => Settings.ShowAllMetadata = !Settings.ShowAllMetadata));
        return stack;
    }

    static TextBlock Note(string text) => new() { Text = text, FontSize = 12, Opacity = 0.45, Margin = new Thickness(16, 0, 0, 0) };

    static TextBlock Link(string text, Action click)
    {
        var t = new TextBlock { Text = text, FontSize = 12, Margin = new Thickness(16, 4, 0, 0), Cursor = new Cursor(StandardCursorType.Hand), HorizontalAlignment = HorizontalAlignment.Left };
        t.Bind(TextBlock.ForegroundProperty, t.GetResourceObservable("PrimaryBrush"));
        t.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            click();
        };
        return t;
    }

    async Task LoadMoreMetadata(FileItem file, (FileId, int) key, string path)
    {
        var entries = await Task.Run(() => Photo.Library.Media.ExifDescribe.DetailsForFile(path));
        // Ignore a result for a file that is no longer shown.
        if (!ReferenceEquals(_file, file) || _moreMetaKey != key) return;
        _moreMeta = entries;
        Render();
    }
}
