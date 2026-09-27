using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Models;
using Photo.Desktop.Services;

namespace Photo.Desktop.Controls;

/// <summary>A photo location cluster (mapClusters.js).</summary>
public sealed class PhotoCluster
{
    public GeoPoint Position;
    public FileId FileId;
    public long Count;
    /// <summary>Area covered by the cluster's members, used to query them when it is opened.</summary>
    public GeoBounds Bounds;
    public List<FileId>? FileIds;
    public List<FileId>? PointIds;

    public PhotoCluster Clone() => new()
    {
        Position = Position, FileId = FileId, Count = Count, Bounds = Bounds,
        FileIds = FileIds?.ToList(), PointIds = PointIds?.ToList(),
    };
}

public sealed record MapViewState(GeoPoint Center, double Zoom);

/// <summary>
/// Photo map (PhotoMapView.vue). Query mode shows the current content as clustered thumbnail markers;
/// location mode shows one pin (file info panel).
/// </summary>
public sealed class PhotoMapView : Panel
{
    static Loc L => Loc.Instance;
    const int DetailZoom = 13, DetailLimit = 500;

    readonly PhotoMapCanvas _map;
    readonly StackPanel _tools = new() { Orientation = Orientation.Horizontal };
    readonly Border _toolsBox;
    readonly TextBlock _count = new() { FontSize = 12, Opacity = 0.8 };
    readonly Border _countBox;
    readonly Border _loading;
    readonly Func<ContentQuery>? _query;
    int _loadRequest, _detailRequest;
    List<AGpsMapPoint> _points = [];
    List<AFile>? _sourceFiles;
    List<AFile> _detailFiles = [];
    GeoBounds? _detailBounds;
    readonly Dictionary<(string Source, int Zoom, int Spacing), List<PhotoCluster>> _levels = new();
    int _dataVersion;
    readonly GeoPoint _pin;

    /// <summary>A single photo marker was clicked.</summary>
    public event Action<FileId>? FileSelected;
    /// <summary>A single photo marker was double-clicked.</summary>
    public event Action<FileId>? FilePreviewed;
    /// <summary>A multi-photo cluster was clicked: its file ids and the view to restore.</summary>
    public event Action<List<FileId>, MapViewState>? ClusterOpened;

    /// <summary>Query map over the current content.</summary>
    public PhotoMapView(Func<ContentQuery> query, MapViewState? restore = null) : this()
    {
        _query = query;
        _map.QueryMode = true;
        _ = Load(restore);
    }

    /// <summary>Single-location map.</summary>
    public PhotoMapView(GeoPoint position, string label) : this()
    {
        _pin = position;
        _map.Pin = position;
        _map.SetView(position, 13);
        _loading.IsVisible = false;
        _countBox.IsVisible = false;
    }

    PhotoMapView()
    {
        ClipToBounds = true;
        _map = new PhotoMapCanvas(this) { MapTheme = MapTheme.Current(UiSettings.Instance.InfoPanel.MapTheme) };
        _map.ViewIdle += () =>
        {
            if (_map.QueryMode) ScheduleDetails();
        };
        _map.ViewChanged += () =>
        {
            if (_map.QueryMode) _map.InvalidateVisual();
            BuildTools();
        };
        Children.Add(_map);

        _toolsBox = new Border { Child = _tools, CornerRadius = new CornerRadius(8), Margin = new Thickness(8), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Opacity = 0 };
        _toolsBox.Bind(Border.BackgroundProperty, _toolsBox.GetResourceObservable("Base100_70Brush"));
        Children.Add(_toolsBox);
        PointerEntered += (_, _) => _toolsBox.Opacity = 1;
        PointerExited += (_, _) => _toolsBox.Opacity = 0;

        _countBox = new Border { Child = _count, CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 4), Margin = new Thickness(8), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
        _countBox.Bind(Border.BackgroundProperty, _countBox.GetResourceObservable("Base100_50Brush"));
        Children.Add(_countBox);

        _loading = new Border { Child = new ProgressBar { IsIndeterminate = true, Width = 120, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        _loading.Bind(Border.BackgroundProperty, _loading.GetResourceObservable("Base200_30Brush"));
        Children.Add(_loading);

        UiSettings.Instance.InfoPanel.PropertyChanged += OnSettingsChanged;
        UiSettings.Instance.Settings.PropertyChanged += OnSettingsChanged;
        DetachedFromVisualTree += (_, _) =>
        {
            UiSettings.Instance.InfoPanel.PropertyChanged -= OnSettingsChanged;
            UiSettings.Instance.Settings.PropertyChanged -= OnSettingsChanged;
        };
        AttachedToVisualTree += (_, _) =>
        {
            UiSettings.Instance.InfoPanel.PropertyChanged -= OnSettingsChanged;
            UiSettings.Instance.Settings.PropertyChanged -= OnSettingsChanged;
            UiSettings.Instance.InfoPanel.PropertyChanged += OnSettingsChanged;
            UiSettings.Instance.Settings.PropertyChanged += OnSettingsChanged;
        };
        BuildTools();
    }

    void OnSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(InfoPanelSettings.MapTheme) or nameof(GeneralSettings.MapProvider) or nameof(GeneralSettings.TiandituToken))
        {
            _map.MapTheme = MapTheme.Current(UiSettings.Instance.InfoPanel.MapTheme);
            _levels.Clear();
            BuildTools();
        }
        if (e.PropertyName is nameof(GeneralSettings.MapMarkerSize))
        {
            _levels.Clear();
            _map.InvalidateVisual();
        }
    }

    void BuildTools()
    {
        _tools.Children.Clear();
        IconButton Tool(string icon, string tip, Action click, bool enabled = true)
        {
            var b = new IconButton { Icon = icon, Tooltip = tip, IsEnabled = enabled };
            b.Click += (_, e) =>
            {
                e.Handled = true;
                click();
            };
            return b;
        }
        _tools.Children.Add(Tool("zoom-out", L.Get("map.zoom_out"), () => _map.ZoomBy(-1), _map.Zoom > _map.MinZoom + 0.01));
        _tools.Children.Add(Tool("zoom-in", L.Get("map.zoom_in"), () => _map.ZoomBy(1), _map.Zoom < _map.MaxZoom - 0.01));
        _tools.Children.Add(Tool("map-center", L.Get("map.zoom_center"), () =>
        {
            if (_map.QueryMode) FitToPoints();
            else _map.SetView(_pin, 13);
        }));
        int theme = UiSettings.Instance.InfoPanel.MapTheme;
        _tools.Children.Add(Tool(theme == 0 ? "map-default" : "map-satellite", L.Get(theme == 0 ? "map.standard" : "map.satellite"),
            () => UiSettings.Instance.InfoPanel.MapTheme = theme == 0 ? 1 : 0));
    }

    // ---------------------------------------------------------------------------------
    // Data
    // ---------------------------------------------------------------------------------

    public async Task Load(MapViewState? restore = null)
    {
        if (_query is null) return;
        int request = ++_loadRequest;
        _detailRequest++;
        _loading.IsVisible = true;
        var query = _query();
        var (points, source) = await Task.Run(() =>
        {
            try
            {
                if (query.Source == QuerySource.Query) return (AGpsMapPoint.GetMapPointsFromDb(query.Params), (List<AFile>?)null);
                var files = query.Source == QuerySource.Search ? query.SearchFiles.ToList() : AFile.GetFilesByIds(query.FileIds());
                return (Aggregate(files), files);
            }
            catch (Exception e)
            {
                Log.Error($"Map points failed: {e.Message}");
                return (new List<AGpsMapPoint>(), (List<AFile>?)null);
            }
        });
        if (request != _loadRequest) return;
        _points = points;
        _sourceFiles = source;
        _detailFiles = [];
        _detailBounds = null;
        _dataVersion++;
        _levels.Clear();
        long total = points.Sum(p => p.Count);
        _count.Text = total > 0 ? L.T("map.photo_count", ("count", Fmt.Number(total))) : L.Get("map.no_photos_in_view");
        _loading.IsVisible = false;
        if (restore is not null) _map.SetView(restore.Center, restore.Zoom);
        else if (points.Count > 0) FitToPoints();
        else _map.SetView(new GeoPoint(20, 0), 2);
        _map.InvalidateVisual();
        ScheduleDetails();
    }

    static List<AGpsMapPoint> Aggregate(IEnumerable<AFile> files)
    {
        var cells = new Dictionary<(long, long), (double Lat, double Lon, long Count, FileId FileId)>();
        foreach (var f in files)
        {
            if (f.GpsLocation is not var (lat, lon) || f.Id is not { } id) continue;
            var key = ((long)Math.Round(lat * 100), (long)Math.Round(lon * 100));
            var cell = cells.TryGetValue(key, out var c) ? c : (0, 0, 0, id);
            // The cell's representative is its lowest file id, like MIN(id) in the SQL aggregation.
            cells[key] = (cell.Lat + lat, cell.Lon + lon, cell.Count + 1, id.CompareTo(cell.FileId) < 0 ? id : cell.FileId);
        }
        // The mean of valid coordinates is itself valid.
        return cells.Values.Select(c => new AGpsMapPoint { Position = new GeoPoint(c.Lat / c.Count, c.Lon / c.Count), Count = c.Count, FileId = c.FileId }).ToList();
    }

    void FitToPoints()
    {
        if (GeoBounds.Enclosing(_points.Select(p => p.Position)) is { } bounds) _map.FitBounds(bounds, 64, 13);
    }

    void ScheduleDetails()
    {
        _detailRequest++;
        if (_map.Zoom < DetailZoom || _query is null) return;
        _ = LoadDetails(_detailRequest);
    }

    async Task LoadDetails(int request)
    {
        if (_detailBounds is { } loaded && loaded.Contains(_map.ViewBounds(176))) return;
        var bounds = _map.ViewBounds(352);
        var query = _query!();
        var source = _sourceFiles;
        var files = await Task.Run(() =>
        {
            try
            {
                if (source is not null)
                    return source.Where(f => f.GpsLocation is { } g && bounds.Contains(g)).ToList();
                var p = CloneParams(query.Params);
                p.GpsBounds = bounds;
                return AFile.GetQueryFiles(p, 0, DetailLimit + 1);
            }
            catch { return []; }
        });
        if (request != _detailRequest) return;
        // Never show a truncated detail set as if it were complete.
        _detailBounds = files.Count <= DetailLimit ? bounds : null;
        _detailFiles = files.Count <= DetailLimit ? files : [];
        _dataVersion++;
        _levels.Remove(("details", 0, 0));
        foreach (var key in _levels.Keys.Where(k => k.Source == "details").ToList()) _levels.Remove(key);
        _map.InvalidateVisual();
    }

    static QueryParams CloneParams(QueryParams p) =>
        System.Text.Json.JsonSerializer.Deserialize<QueryParams>(System.Text.Json.JsonSerializer.Serialize(p))!;

    // ---------------------------------------------------------------------------------
    // Clustering (Leaflet.markercluster distance grid, built per zoom from the level below)
    // ---------------------------------------------------------------------------------

    internal List<PhotoCluster> VisibleClusters(int zoom, int spacing)
    {
        bool details = zoom >= DetailZoom && _detailFiles.Count > 0 && _detailBounds is { } b && b.Contains(_map.ViewBounds(176));
        string source = details ? "details" : "overview";
        if (!_levels.ContainsKey((source, zoom, spacing)))
        {
            List<PhotoCluster> input = details
                ? _detailFiles.Where(f => f.GpsLocation is not null && f.Id is not null).OrderBy(f => f.Id).Select(f => new PhotoCluster
                {
                    Position = f.GpsLocation!.Value, FileId = f.Id!.Value, Count = 1, FileIds = [f.Id!.Value],
                }).ToList()
                : _points.Select(p => new PhotoCluster { Position = p.Position, FileId = p.FileId, Count = p.Count, PointIds = [p.FileId] }).ToList();
            double padding = details ? 0.0001 : 0.01;
            foreach (var c in input) c.Bounds = GeoBounds.Around(c.Position, padding);
            var children = input;
            for (int z = _map.MaxZoom; z >= 0; z--)
            {
                children = Cluster(children, z, spacing);
                _levels[(source, z, spacing)] = children;
            }
        }
        var clusters = _levels.GetValueOrDefault((source, zoom, spacing)) ?? [];
        return clusters;
    }

    static List<PhotoCluster> Cluster(List<PhotoCluster> points, int zoom, int spacing)
    {
        var cells = new Dictionary<(int, int), List<(Point Pixel, PhotoCluster Cluster)>>();
        var result = new List<PhotoCluster>();
        foreach (var point in points.OrderByDescending(p => p.Count).ThenBy(p => p.FileId).ThenBy(p => p.Position.Latitude).ThenBy(p => p.Position.Longitude))
        {
            var pixel = TileMap.WorldPixel(point.Position, zoom);
            int x = (int)Math.Floor(pixel.X / spacing), y = (int)Math.Floor(pixel.Y / spacing);
            PhotoCluster? nearest = null;
            double distance = double.MaxValue;
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                if (!cells.TryGetValue((x + dx, y + dy), out var list)) continue;
                foreach (var (p, c) in list)
                {
                    double d = (p.X - pixel.X) * (p.X - pixel.X) + (p.Y - pixel.Y) * (p.Y - pixel.Y);
                    if (d < spacing * spacing && d < distance)
                    {
                        nearest = c;
                        distance = d;
                    }
                }
            }
            if (nearest is not null)
            {
                nearest.Count += point.Count;
                if (nearest.FileIds is not null && point.FileIds is not null) nearest.FileIds.AddRange(point.FileIds);
                if (nearest.PointIds is not null && point.PointIds is not null) nearest.PointIds.AddRange(point.PointIds);
                nearest.Bounds = nearest.Bounds.Union(point.Bounds);
            }
            else
            {
                var cluster = point.Clone();
                result.Add(cluster);
                if (!cells.TryGetValue((x, y), out var list)) cells[(x, y)] = list = [];
                list.Add((pixel, cluster));
            }
        }
        return result;
    }

    // ---------------------------------------------------------------------------------
    // Interaction
    // ---------------------------------------------------------------------------------

    internal void OnMarkerClick(PhotoCluster cluster)
    {
        if (cluster.Count == 1)
        {
            FileSelected?.Invoke(cluster.FileId);
            return;
        }
        _ = OpenCluster(cluster);
    }

    internal void OnMarkerDoubleClick(PhotoCluster cluster)
    {
        if (cluster.Count == 1) FilePreviewed?.Invoke(cluster.FileId);
    }

    async Task OpenCluster(PhotoCluster cluster)
    {
        var view = new MapViewState(_map.Center, _map.Zoom);
        var ids = cluster.FileIds;
        if (ids is null && _query is not null)
        {
            // Resolve the members: files in the cluster's bounding box whose 0.01° cell matches a member point.
            var query = _query();
            var source = _sourceFiles;
            ids = await Task.Run(() =>
            {
                try
                {
                    var reps = source is not null
                        ? source.Where(f => f.Id is { } id && cluster.PointIds!.Contains(id)).ToList()
                        : AFile.GetFilesByIds(cluster.PointIds!);
                    // Must round like the aggregation that produced the points: C# in memory, SQLite ROUND otherwise.
                    string Cell(GeoPoint g, bool local) => local
                        ? $"{Math.Round(g.Latitude * 100)}:{Math.Round(g.Longitude * 100)}"
                        : $"{Math.Round(g.Latitude * 100, MidpointRounding.AwayFromZero)}:{Math.Round(g.Longitude * 100, MidpointRounding.AwayFromZero)}";
                    bool local = source is not null;
                    var cells = reps.Where(f => f.GpsLocation is not null).Select(f => Cell(f.GpsLocation!.Value, local)).ToHashSet();
                    List<AFile> files;
                    if (source is not null) files = source;
                    else
                    {
                        var p = CloneParams(query.Params);
                        p.GpsBounds = cluster.Bounds;
                        files = AFile.GetQueryFiles(p, 0, 0);
                    }
                    return files.Where(f => f.GpsLocation is { } g && cells.Contains(Cell(g, local))).Select(f => f.Id).OfType<FileId>().ToList();
                }
                catch { return []; }
            });
        }
        if (ids is { Count: > 0 }) ClusterOpened?.Invoke(ids, view);
    }

    /// <summary>The tile map with photo markers.</summary>
    sealed class PhotoMapCanvas(PhotoMapView owner) : TileMap
    {
        public bool QueryMode;
        public GeoPoint? Pin;
        readonly List<(Rect Box, PhotoCluster Cluster)> _hits = [];
        readonly Dictionary<FileId, Bitmap?> _thumbs = new();
        readonly HashSet<FileId> _loading = [];

        int MarkerSize => UiSettings.Instance.Settings.MapMarkerSize is var s and > 0 ? s : 64;

        protected override void RenderOverlay(DrawingContext ctx)
        {
            _hits.Clear();
            if (Pin is { } pin)
            {
                var p = ToView(pin);
                DrawPin(ctx, p);
                return;
            }
            if (!QueryMode) return;
            int size = MarkerSize;
            int spacing = (int)Math.Round(size * 0.75);
            int zoom = (int)Math.Floor(Zoom);
            var accent = this.FindResource("PrimaryBrush") as IBrush ?? Brushes.DodgerBlue;
            foreach (var cluster in owner.VisibleClusters(zoom, spacing))
            {
                var anchor = ToView(cluster.Position);
                var box = new Rect(anchor.X - size / 2.0, anchor.Y - size - 8, size, size);
                if (box.Right < -size || box.Left > Bounds.Width + size || box.Bottom < -size || box.Top > Bounds.Height + size) continue;
                _hits.Add((box, cluster));
                // White frame with shadow, thumbnail, pointer tail, count badge.
                var frame = box.Inflate(3);
                ctx.DrawRectangle(Brushes.White, null, frame, 6, 6, new BoxShadows(BoxShadow.Parse("0 2 6 0 #60000000")));
                var tail = new StreamGeometry();
                using (var g = tail.Open())
                {
                    g.BeginFigure(new Point(anchor.X - 6, frame.Bottom - 1), true);
                    g.LineTo(new Point(anchor.X, anchor.Y));
                    g.LineTo(new Point(anchor.X + 6, frame.Bottom - 1));
                    g.EndFigure(true);
                }
                ctx.DrawGeometry(Brushes.White, null, tail);
                if (Thumb(cluster.FileId) is { } thumb)
                {
                    using (ctx.PushClip(new RoundedRect(box, 4)))
                    {
                        double scale = Math.Max(box.Width / thumb.Size.Width, box.Height / thumb.Size.Height);
                        var w = thumb.Size.Width * scale;
                        var h = thumb.Size.Height * scale;
                        ctx.DrawImage(thumb, new Rect(thumb.Size), new Rect(box.Center.X - w / 2, box.Center.Y - h / 2, w, h));
                    }
                }
                else ctx.FillRectangle(new SolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD)), box, 4);
                if (cluster.Count > 1)
                {
                    var label = cluster.Count > 999 ? "999+" : cluster.Count.ToString();
                    var text = new FormattedText(label, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, weight: FontWeight.Bold), 11, Brushes.White);
                    var badge = new Rect(frame.Right - text.Width - 10, frame.Top - 8, text.Width + 12, 18);
                    ctx.DrawRectangle(accent, null, badge, 9, 9);
                    ctx.DrawText(text, new Point(badge.X + 6, badge.Y + (18 - text.Height) / 2));
                }
            }
        }

        static void DrawPin(DrawingContext ctx, Point p)
        {
            var head = new Point(p.X, p.Y - 22);
            var body = new StreamGeometry();
            using (var g = body.Open())
            {
                g.BeginFigure(p, true);
                g.LineTo(new Point(head.X - 9, head.Y + 4));
                g.ArcTo(new Point(head.X + 9, head.Y + 4), new Size(10, 10), 0, true, SweepDirection.Clockwise);
                g.EndFigure(true);
            }
            ctx.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x2A, 0x81, 0xCB)), new Pen(Brushes.White, 1.5), body);
            ctx.DrawEllipse(Brushes.White, null, head, 3.5, 3.5);
        }

        Bitmap? Thumb(FileId fileId)
        {
            if (_thumbs.TryGetValue(fileId, out var bitmap)) return bitmap;
            if (_loading.Add(fileId))
            {
                _ = ThumbnailLoader.Instance.LoadAsync(fileId).ContinueWith(t =>
                {
                    global::Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        _loading.Remove(fileId);
                        _thumbs[fileId] = t.IsCompletedSuccessfully ? t.Result : null;
                        if (_thumbs.Count > 2000) _thumbs.Clear();
                        InvalidateVisual();
                    });
                });
            }
            return null;
        }

        PhotoCluster? HitTest(Point p)
        {
            for (int i = _hits.Count - 1; i >= 0; i--)
                if (_hits[i].Box.Inflate(3).Contains(p)) return _hits[i].Cluster;
            return null;
        }

        protected override void OnMapClick(Point p, KeyModifiers modifiers)
        {
            if (HitTest(p) is { } cluster) owner.OnMarkerClick(cluster);
        }

        protected override bool OnMapDoubleClick(Point p)
        {
            if (HitTest(p) is not { } cluster) return false;
            owner.OnMarkerDoubleClick(cluster);
            return true;
        }
    }
}
