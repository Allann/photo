using System.Collections.Concurrent;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Photo.Desktop.Services;

namespace Photo.Desktop.Controls;

/// <summary>Map tile source (mapProviders.js): one or more stacked raster layers.</summary>
public sealed record MapTheme(int MaxZoom, IReadOnlyList<string> Layers, string Attribution)
{
    static string Tianditu(string layer, string token) =>
        $"https://t{{s}}.tianditu.gov.cn/{layer}_w/wmts?SERVICE=WMTS&REQUEST=GetTile&VERSION=1.0.0&LAYER={layer[..3]}&STYLE=default&TILEMATRIXSET=w&TILEMATRIX={{z}}&TILEROW={{y}}&TILECOL={{x}}&FORMAT=tiles&tk={Uri.EscapeDataString(token)}";

    public static MapTheme Current(int themeIndex)
    {
        var s = UiSettings.Instance.Settings;
        var token = s.TiandituToken.Trim();
        if (s.MapProvider == "tianditu" && token.Length > 0)
            return themeIndex == 1
                ? new MapTheme(18, [Tianditu("img", token), Tianditu("cia", token)], "Tianditu")
                : new MapTheme(18, [Tianditu("vec", token), Tianditu("cva", token)], "Tianditu");
        return themeIndex == 1
            ? new MapTheme(17, ["https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}"], "Powered by Esri")
            : new MapTheme(19, ["https://tile.openstreetmap.org/{z}/{x}/{y}.png"], "OpenStreetMap");
    }
}

/// <summary>Downloads and caches raster tiles (memory LRU + on-disk cache).</summary>
public static class TileCache
{
    static readonly HttpClient Http = CreateClient();
    static readonly ConcurrentDictionary<string, Task<Bitmap?>> Pending = new();
    static readonly Dictionary<string, Bitmap> Memory = new();
    static readonly LinkedList<string> Order = new();
    static readonly object Lock = new();
    const int MemoryLimit = 600;
    static readonly string DiskDir = Path.Combine(AppConfig.GetAppDataDir(), "map-tiles");

    static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        // OpenStreetMap's tile policy requires an identifying User-Agent.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Photo-Desktop/1.0");
        return client;
    }

    public static string Url(string template, int z, int x, int y)
    {
        var url = template.Replace("{z}", z.ToString()).Replace("{x}", x.ToString()).Replace("{y}", y.ToString());
        if (url.Contains("{s}")) url = url.Replace("{s}", ((x + y) % 8).ToString());
        return url;
    }

    public static Bitmap? TryGet(string url)
    {
        lock (Lock)
        {
            if (!Memory.TryGetValue(url, out var bitmap)) return null;
            Order.Remove(url);
            Order.AddFirst(url);
            return bitmap;
        }
    }

    public static Task<Bitmap?> Load(string url) => Pending.GetOrAdd(url, u => Task.Run(async () =>
    {
        try
        {
            var file = Path.Combine(DiskDir, Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(u))) + ".tile");
            byte[]? data = null;
            if (File.Exists(file) && File.GetLastWriteTimeUtc(file) > DateTime.UtcNow.AddDays(-30)) data = await File.ReadAllBytesAsync(file);
            if (data is null)
            {
                data = await Http.GetByteArrayAsync(u);
                try
                {
                    Directory.CreateDirectory(DiskDir);
                    await File.WriteAllBytesAsync(file, data);
                }
                catch { }
            }
            using var ms = new MemoryStream(data);
            var bitmap = new Bitmap(ms);
            lock (Lock)
            {
                Memory[u] = bitmap;
                Order.AddFirst(u);
                while (Order.Count > MemoryLimit)
                {
                    Memory.Remove(Order.Last!.Value);
                    Order.RemoveLast();
                }
            }
            return bitmap;
        }
        catch { return null; }
        finally { Pending.TryRemove(u, out _); }
    }));
}

/// <summary>
/// Slippy map (EPSG:3857, 256px tiles) with drag panning and wheel zoom around the cursor.
/// Overlays are drawn by <see cref="RenderOverlay"/> in view coordinates.
/// </summary>
public class TileMap : Control
{
    const double TileSize = 256;
    double _zoom = 2;
    Point _centerWorld;           // world pixels at zoom 0 scale (0..256)
    bool _dragging, _moved;
    Point _dragStart;
    Point _dragCenter;
    MapTheme _theme = MapTheme.Current(0);
    DispatcherTimer? _idleTimer;

    public TileMap()
    {
        ClipToBounds = true;
        _centerWorld = Project(20, 0);
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public event Action? ViewChanged;
    /// <summary>A view change settled (after panning/zooming stops).</summary>
    public event Action? ViewIdle;

    public double Zoom => _zoom;
    public int MaxZoom => _theme.MaxZoom;
    public double MinZoom => Math.Max(1, Math.Log2(Math.Max(Bounds.Width, Bounds.Height) / TileSize));

    public MapTheme MapTheme
    {
        get => _theme;
        set
        {
            _theme = value;
            if (_zoom > value.MaxZoom) SetView(Center, value.MaxZoom);
            InvalidateVisual();
        }
    }

    public GeoPoint Center
    {
        get
        {
            // The centre is kept inside the world, so only float noise can push it past a limit.
            var (lat, lon) = Unproject(_centerWorld);
            return new GeoPoint(Math.Clamp(lat, -90, 90), Math.Clamp(lon, -180, 180));
        }
    }

    public static Point Project(double lat, double lon)
    {
        lat = Math.Clamp(lat, -85.0511287798, 85.0511287798);
        double sin = Math.Sin(lat * Math.PI / 180);
        return new Point(TileSize * (lon / 360 + 0.5), TileSize * (0.5 - Math.Log((1 + sin) / (1 - sin)) / (4 * Math.PI)));
    }

    public static (double Lat, double Lon) Unproject(Point world)
    {
        double lon = world.X / TileSize * 360 - 180;
        double n = Math.PI - 2 * Math.PI * world.Y / TileSize;
        double lat = 180 / Math.PI * Math.Atan(Math.Sinh(n));
        return (lat, lon);
    }

    double Scale => Math.Pow(2, _zoom);

    /// <summary>View coordinates of a position.</summary>
    public Point ToView(GeoPoint position)
    {
        var w = Project(position.Latitude, position.Longitude);
        return new Point((w.X - _centerWorld.X) * Scale + Bounds.Width / 2, (w.Y - _centerWorld.Y) * Scale + Bounds.Height / 2);
    }

    public (double Lat, double Lon) FromView(Point p) =>
        Unproject(new Point(_centerWorld.X + (p.X - Bounds.Width / 2) / Scale, _centerWorld.Y + (p.Y - Bounds.Height / 2) / Scale));

    /// <summary>
    /// Visible bounds plus a padding in pixels. A view panned across Â±180Â° yields bounds that
    /// cross the antimeridian rather than being cut off at the edge.
    /// </summary>
    public GeoBounds ViewBounds(double padding = 0)
    {
        var (maxLat, minLon) = FromView(new Point(-padding, -padding));
        var (minLat, maxLon) = FromView(new Point(Bounds.Width + padding, Bounds.Height + padding));
        return GeoBounds.FromViewport(minLat, minLon, maxLat, maxLon);
    }

    /// <summary>Pixel position at an integer zoom (clustering works in these units).</summary>
    public static Point WorldPixel(GeoPoint position, int zoom)
    {
        var p = Project(position.Latitude, position.Longitude);
        double s = Math.Pow(2, zoom);
        return new Point(p.X * s, p.Y * s);
    }

    public void SetView(GeoPoint center, double zoom)
    {
        _zoom = Math.Clamp(zoom, MinZoom, _theme.MaxZoom);
        _centerWorld = Project(center.Latitude, center.Longitude);
        ClampCenter();
        Changed();
    }

    public void FitBounds(GeoBounds bounds, double padding = 48, double maxZoom = 13)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            _pendingFit = (bounds, padding, maxZoom);
            return;
        }
        var a = Project(bounds.MaxLatitude, bounds.MinLongitude);
        var b = Project(bounds.MinLatitude, bounds.MaxLongitude);
        double w = Math.Max(1e-9, b.X - a.X), h = Math.Max(1e-9, b.Y - a.Y);
        double zoom = Math.Log2(Math.Min((Bounds.Width - 2 * padding) / w, (Bounds.Height - 2 * padding) / h));
        zoom = Math.Floor(Math.Min(zoom, maxZoom));
        _zoom = Math.Clamp(zoom, MinZoom, _theme.MaxZoom);
        _centerWorld = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
        ClampCenter();
        Changed();
    }

    (GeoBounds Bounds, double Padding, double MaxZoom)? _pendingFit;

    public void ZoomBy(double delta, Point? around = null)
    {
        var p = around ?? new Point(Bounds.Width / 2, Bounds.Height / 2);
        var before = FromView(p);
        double next = Math.Clamp(_zoom + delta, MinZoom, _theme.MaxZoom);
        if (Math.Abs(next - _zoom) < 1e-6) return;
        _zoom = next;
        // Keep the point under the cursor fixed.
        var world = Project(before.Lat, before.Lon);
        _centerWorld = new Point(world.X - (p.X - Bounds.Width / 2) / Scale, world.Y - (p.Y - Bounds.Height / 2) / Scale);
        ClampCenter();
        Changed();
    }

    void ClampCenter()
    {
        double halfH = Bounds.Height / 2 / Scale;
        double y = TileSize - halfH < halfH ? TileSize / 2 : Math.Clamp(_centerWorld.Y, halfH, TileSize - halfH);
        double x = ((_centerWorld.X % TileSize) + TileSize) % TileSize;
        _centerWorld = new Point(x, y);
    }

    void Changed()
    {
        InvalidateVisual();
        ViewChanged?.Invoke();
        _idleTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background, (_, _) =>
        {
            _idleTimer!.Stop();
            ViewIdle?.Invoke();
        });
        _idleTimer.Stop();
        _idleTimer.Start();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (_pendingFit is { } f && e.NewSize.Width > 0)
        {
            _pendingFit = null;
            FitBounds(f.Bounds, f.Padding, f.MaxZoom);
            return;
        }
        if (_zoom < MinZoom) _zoom = MinZoom;
        ClampCenter();
        Changed();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _dragging = true;
        _moved = false;
        _dragStart = e.GetPosition(this);
        _dragCenter = _centerWorld;
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging) return;
        var delta = e.GetPosition(this) - _dragStart;
        if (!_moved && Math.Abs(delta.X) + Math.Abs(delta.Y) < 4) return;
        _moved = true;
        Cursor = new Cursor(StandardCursorType.SizeAll);
        _centerWorld = new Point(_dragCenter.X - delta.X / Scale, _dragCenter.Y - delta.Y / Scale);
        ClampCenter();
        Changed();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragging) return;
        _dragging = false;
        Cursor = new Cursor(StandardCursorType.Hand);
        e.Pointer.Capture(null);
        if (!_moved) OnMapClick(e.GetPosition(this), e.KeyModifiers);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        ZoomBy(e.Delta.Y > 0 ? 1 : -1, e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnDoubleTapped(TappedEventArgs e)
    {
        base.OnDoubleTapped(e);
        if (!OnMapDoubleClick(e.GetPosition(this))) ZoomBy(1, e.GetPosition(this));
    }

    /// <summary>A click without dragging (marker hit testing).</summary>
    protected virtual void OnMapClick(Point p, KeyModifiers modifiers) { }

    /// <summary>Return true to suppress the default double-click zoom.</summary>
    protected virtual bool OnMapDoubleClick(Point p) => false;

    public override void Render(DrawingContext ctx)
    {
        var size = Bounds.Size;
        ctx.FillRectangle(new SolidColorBrush(Color.FromRgb(0xAA, 0xD3, 0xDF)), new Rect(size));
        int z = (int)Math.Clamp(Math.Round(_zoom), 0, _theme.MaxZoom);
        double tileScale = Math.Pow(2, _zoom - z);
        double tile = TileSize * tileScale;
        int n = 1 << z;
        // Top-left world pixel at zoom z.
        double worldScale = Math.Pow(2, z);
        double left = _centerWorld.X * worldScale - size.Width / 2 / tileScale;
        double top = _centerWorld.Y * worldScale - size.Height / 2 / tileScale;
        int x0 = (int)Math.Floor(left / TileSize), y0 = (int)Math.Floor(top / TileSize);
        int x1 = (int)Math.Floor((left + size.Width / tileScale) / TileSize), y1 = (int)Math.Floor((top + size.Height / tileScale) / TileSize);
        bool missing = false;
        using (ctx.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.MediumQuality }))
        {
            for (int ty = Math.Max(0, y0); ty <= Math.Min(n - 1, y1); ty++)
            {
                for (int tx = x0; tx <= x1; tx++)
                {
                    int wx = ((tx % n) + n) % n;
                    var dest = new Rect((tx * TileSize - left) * tileScale, (ty * TileSize - top) * tileScale, tile + 0.5, tile + 0.5);
                    foreach (var layer in _theme.Layers)
                    {
                        var url = TileCache.Url(layer, z, wx, ty);
                        if (TileCache.TryGet(url) is { } bitmap) ctx.DrawImage(bitmap, new Rect(bitmap.Size), dest);
                        else
                        {
                            missing = true;
                            DrawParent(ctx, layer, z, wx, ty, dest);
                            _ = TileCache.Load(url).ContinueWith(t =>
                            {
                                if (t.Result is not null) Dispatcher.UIThread.Post(InvalidateVisual);
                            });
                        }
                    }
                }
            }
        }
        _ = missing;
        RenderOverlay(ctx);
        var attribution = new FormattedText(_theme.Attribution, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 10, Brushes.Black);
        var box = new Rect(size.Width - attribution.Width - 8, size.Height - attribution.Height - 4, attribution.Width + 8, attribution.Height + 4);
        ctx.FillRectangle(new SolidColorBrush(Color.FromArgb(180, 255, 255, 255)), box);
        ctx.DrawText(attribution, new Point(box.X + 4, box.Y + 2));
    }

    /// <summary>While a tile loads, stretch the cached lower-zoom tile that covers it.</summary>
    static void DrawParent(DrawingContext ctx, string layer, int z, int x, int y, Rect dest)
    {
        for (int up = 1; up <= 4 && z - up >= 0; up++)
        {
            int px = x >> up, py = y >> up;
            if (TileCache.TryGet(TileCache.Url(layer, z - up, px, py)) is not { } parent) continue;
            int div = 1 << up;
            double part = parent.Size.Width / div;
            var src = new Rect((x - (px << up)) * part, (y - (py << up)) * part, part, part);
            ctx.DrawImage(parent, src, dest);
            return;
        }
    }

    /// <summary>Draw markers on top of the tiles.</summary>
    protected virtual void RenderOverlay(DrawingContext ctx) { }
}
