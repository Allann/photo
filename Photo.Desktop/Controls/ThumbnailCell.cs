using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Models;
using Photo.Desktop.Theming;

namespace Photo.Desktop.Controls;

/// <summary>Display options shared by every cell of one grid (Thumbnail.vue props + grid settings).</summary>
public sealed class GridCellContext
{
    public GridStyle Style { get; set; }
    public int Scaling { get; set; } = 1;
    public bool SquareCorners { get; set; }
    public int LabelPrimary { get; set; } = 1;
    public int LabelSecondary { get; set; } = 3;
    public int ThumbnailBadge { get; set; }
    public double GridSize { get; set; } = 160;
    public bool SelectMode { get; set; }
    public bool IsContentActive { get; set; } = true;
    public bool IsFilmstrip { get; set; }
    public int ActiveIndex { get; set; } = -1;
    public Func<FileId, string?>? DedupStatus { get; set; }
    public ISet<FileId> DraggedIds { get; set; } = new HashSet<FileId>();

    public bool IsGeometry => Style is GridStyle.Justified or GridStyle.Masonry;
}

/// <summary>A gallery thumbnail rendered directly (no per-cell visual tree) for fast recycling.</summary>
public sealed class ThumbnailCell : Control
{
    readonly GridCellContext _ctx;
    FileItem? _item;
    bool _hover;
    bool _pressed;
    Point _pressPoint;
    PointerPressedEventArgs? _pressEvent;
    FormattedText? _primaryText, _secondaryText;
    int _textVersion = -1;
    double _textWidth;

    static Bitmap? _placeholder;

    public int FileIndex { get; private set; } = -1;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _shareStatus = Infrastructure.AppEvents.On(Community.ShareQueue.ChangedEvent, _ => InvalidateVisual());
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _shareStatus?.Dispose();
        _shareStatus = null;
    }

    IDisposable? _shareStatus;
    public FileItem? Item => _item;

    public event Action<ThumbnailCell, KeyModifiers>? Clicked;
    public event Action<ThumbnailCell, KeyModifiers>? DoubleClicked;
    public event Action<ThumbnailCell, bool>? SelectToggled;
    public event Action<ThumbnailCell, Point>? MenuRequested;
    /// <summary>A drag gesture began; carries the original press (DragDrop.DoDragDropAsync needs it).</summary>
    public event Action<ThumbnailCell, PointerPressedEventArgs>? DragStarted;
    /// <summary>The pointer entered (true) or left (false) the cell.</summary>
    public event Action<ThumbnailCell, bool>? HoverChanged;

    public ThumbnailCell(GridCellContext context)
    {
        _ctx = context;
        Cursor = new Cursor(StandardCursorType.Hand);
        ClipToBounds = false;
    }

    public void Bind(FileItem? item, int fileIndex)
    {
        if (!ReferenceEquals(_item, item))
        {
            if (_item is not null) _item.PropertyChanged -= OnItemChanged;
            _item = item;
            if (_item is not null) _item.PropertyChanged += OnItemChanged;
            _textVersion = -1;
        }
        FileIndex = fileIndex;
        InvalidateVisual();
    }

    public void Unbind()
    {
        if (_item is not null) _item.PropertyChanged -= OnItemChanged;
        _item = null;
        FileIndex = -1;
        _hover = false;
    }

    void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(FileItem.Version) or nameof(FileItem.File)) _textVersion = -1;
        InvalidateVisual();
    }

    bool IsActive => FileIndex >= 0 && FileIndex == _ctx.ActiveIndex;
    bool IsSelected => _item is not null && (_ctx.SelectMode ? _item.IsSelected : IsActive);
    double Radius => _ctx.SquareCorners ? 0 : ThemeManager.Current.RadiusBox;

    /// <summary>The image area inside the cell.</summary>
    /// <summary>The image area inside the cell (hover previews overlay it).</summary>
    public Rect ImageRect
    {
        get
        {
            var b = new Rect(Bounds.Size);
            if (_ctx.Style == GridStyle.Card)
            {
                double size = Math.Max(1, Math.Min(b.Width - 12, _ctx.IsFilmstrip ? b.Width - 12 : _ctx.GridSize));
                return new Rect((b.Width - size) / 2, 6, size, size);
            }
            return b.Deflate(2);
        }
    }

    Rect MoreButtonRect { get { var r = ImageRect; return new Rect(r.Right - 26, r.Y + 2, 24, 24); } }
    Rect CheckboxRect { get { var r = ImageRect; return new Rect(r.Right - 24, r.Y + 4, 20, 20); } }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        _hover = true;
        HoverChanged?.Invoke(this, true);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = false;
        HoverChanged?.Invoke(this, false);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_item is null) return;
        var point = e.GetCurrentPoint(this);
        var pos = point.Position;
        if (point.Properties.IsRightButtonPressed)
        {
            e.Handled = true;
            MenuRequested?.Invoke(this, pos);
            return;
        }
        if (!point.Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        if (_ctx.SelectMode && CheckboxRect.Inflate(4).Contains(pos))
        {
            SelectToggled?.Invoke(this, (e.KeyModifiers & KeyModifiers.Shift) != 0);
            return;
        }
        if (!_ctx.SelectMode && (_hover || IsSelected) && MoreButtonRect.Contains(pos))
        {
            MenuRequested?.Invoke(this, new Point(MoreButtonRect.Right, MoreButtonRect.Bottom));
            return;
        }
        if (e.ClickCount >= 2)
        {
            DoubleClicked?.Invoke(this, e.KeyModifiers);
            return;
        }
        _pressed = true;
        _pressPoint = pos;
        _pressEvent = e;
        Clicked?.Invoke(this, e.KeyModifiers);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_pressed || _item is null) return;
        var pos = e.GetPosition(this);
        if (Math.Abs(pos.X - _pressPoint.X) + Math.Abs(pos.Y - _pressPoint.Y) > 8)
        {
            _pressed = false;
            if (_pressEvent is { } press) DragStarted?.Invoke(this, press);
            _pressEvent = null;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _pressed = false;
        _pressEvent = null;
    }

    public override void Render(DrawingContext ctx)
    {
        var bounds = new Rect(Bounds.Size);
        var palette = ThemeManager.Current;
        if (_item is null)
        {
            ctx.DrawRectangle(new SolidColorBrush(palette["base-200"], 0.7), null, new RoundedRect(ImageRect, Radius));
            return;
        }

        double opacity = _ctx.DraggedIds.Contains(_item.Id) ? 0.5 : 1;
        using var opacityState = ctx.PushOpacity(opacity);
        bool selected = IsSelected;
        bool active = IsActive;
        var primary = palette["primary"];

        // Card background/border (Thumbnail.vue root div).
        var outer = bounds.Deflate(2);
        IBrush? background = null;
        if (_ctx.Style == GridStyle.Card && selected) background = new SolidColorBrush(palette["base-100"]);
        else if (_hover) background = new SolidColorBrush(palette["base-100"], 0.3);
        IPen? border = active ? new Pen(new SolidColorBrush(primary, _ctx.IsContentActive ? 1 : 0.5), 2) : null;
        if (background is not null || border is not null)
            ctx.DrawRectangle(background, border, new RoundedRect(outer, Radius));

        var image = ImageRect;
        var clip = new RoundedRect(image, Radius);
        using (ctx.PushClip(clip))
        {
            ctx.DrawRectangle(new SolidColorBrush(palette["base-200"], 0.7), null, image);
            var bitmap = _item.Thumbnail;
            if (bitmap is not null)
            {
                bool zoom = (_ctx.Style != GridStyle.Card) && (_hover || (_ctx.SelectMode && selected));
                DrawBitmap(ctx, bitmap, image, _item.Rotate, zoom ? 1.15 : 1.0);
            }
            else if (_item.ThumbState == ThumbState.Failed)
            {
                _placeholder ??= LoadPlaceholder();
                if (_placeholder is not null)
                {
                    double s = Math.Min(48, Math.Min(image.Width, image.Height) * 0.4);
                    ctx.DrawImage(_placeholder, new Rect(image.Center.X - s / 2, image.Center.Y - s / 2, s, s));
                }
            }
            DrawBadges(ctx, image);
        }

        if (_ctx.SelectMode) DrawCheckbox(ctx, selected, primary);
        else if (_hover || selected) DrawMoreButton(ctx, palette);

        if (_ctx.Style == GridStyle.Card) DrawLabels(ctx, image, selected, palette);
    }

    static Bitmap? LoadPlaceholder()
    {
        try { return new Bitmap(AssetLoader.Open(new Uri("avares://Photo.Desktop/Assets/image-file.png"))); }
        catch { return null; }
    }

    void DrawBitmap(DrawingContext ctx, Bitmap bitmap, Rect area, int rotate, double zoom)
    {
        int angle = ((rotate % 360) + 360) % 360;
        bool swapped = angle % 180 != 0;
        double bw = bitmap.Size.Width, bh = bitmap.Size.Height;
        double rw = swapped ? bh : bw, rh = swapped ? bw : bh;
        int scaling = _ctx.IsGeometry ? 1 : _ctx.Scaling;
        double sx, sy;
        switch (scaling)
        {
            case 0:
                sx = sy = Math.Min(area.Width / rw, area.Height / rh);
                break;
            case 2:
                sx = area.Width / rw;
                sy = area.Height / rh;
                break;
            default:
                sx = sy = Math.Max(area.Width / rw, area.Height / rh);
                break;
        }
        sx *= zoom;
        sy *= zoom;
        double frameW = bw * (swapped ? sy : sx);
        double frameH = bh * (swapped ? sx : sy);
        var center = area.Center;
        var frame = new Rect(center.X - frameW / 2, center.Y - frameH / 2, frameW, frameH);
        if (angle == 0)
        {
            ctx.DrawImage(bitmap, frame);
            return;
        }
        var transform = Matrix.CreateTranslation(-center.X, -center.Y)
                        * Matrix.CreateRotation(angle * Math.PI / 180)
                        * Matrix.CreateTranslation(center.X, center.Y);
        using (ctx.PushTransform(transform)) ctx.DrawImage(bitmap, frame);
    }

    static readonly IBrush BadgeMutedBackground = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0));
    static readonly IPen BadgeBorder = new Pen(new SolidColorBrush(Color.FromArgb(0x38, 255, 255, 255)), 1);
    static readonly IBrush BadgeText = new SolidColorBrush(Color.FromArgb(0xF0, 255, 255, 255));
    static readonly Typeface BadgeFont = new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);

    internal sealed record BadgePart(string? Icon, string? Text, IBrush? IconBrush = null, double IconRotation = 0);

    void DrawBadges(DrawingContext ctx, Rect image)
    {
        var file = _item!.File;
        DrawBadgeRow(ctx, image.X + 2, image.Y + 2, TopBadges(file, _item.Rotate, ThemeManager.Current));

        var bottom = BottomBadges(file, _ctx.DedupStatus?.Invoke(_item.Id));
        double by = image.Bottom - 22;
        DrawSummaryBadge(ctx, image.X + 2, bottom.Count > 0 ? by - 22 : by, ThumbnailBadgeText(file));
        DrawBadgeRow(ctx, image.X + 2, by, bottom);
    }

    void DrawBadgeRow(DrawingContext ctx, double x, double y, List<List<BadgePart>> badges)
    {
        foreach (var badge in badges) x += DrawBadge(ctx, x, y, badge, BadgeMutedBackground) + 2;
    }

    void DrawSummaryBadge(DrawingContext ctx, double x, double y, string summary)
    {
        if (!string.IsNullOrEmpty(summary)) DrawBadge(ctx, x, y, [new(null, summary)], BadgeMutedBackground);
    }

    /// <summary>Top-left, in order: favourite or rating (with the culling flag), file metadata, Community status.</summary>
    internal static List<List<BadgePart>> TopBadges(AFile file, int rotate, ThemePalette palette)
    {
        List<List<BadgePart>> top = [];
        top.AddRange(RatingBadges(file, palette));
        top.AddRange(MetaBadges(file, rotate));
        top.AddRange(CommunityBadges(file, palette));
        return top;
    }

    /// <summary>A heart (favourite, with its rating) or a star (rating), followed by the culling flag; or the flag alone.</summary>
    static IEnumerable<List<BadgePart>> RatingBadges(AFile file, ThemePalette palette)
    {
        List<BadgePart> parts = [.. LeadPart(file, palette), .. CullingPart(file.CullingFlag ?? 0, palette)];
        return parts.Count > 0 ? [parts] : [];
    }

    static IEnumerable<BadgePart> LeadPart(AFile file, ThemePalette palette)
    {
        var rating = RatingText(file.Rating ?? 0);
        if (file.IsFavorite == true) return [new("heart-fill", rating, new SolidColorBrush(palette["error"]))];
        return rating is null ? [] : [new("star-filled", rating, new SolidColorBrush(palette["warning"]))];
    }

    static string? RatingText(int rating) => rating > 0 ? rating.ToString(CultureInfo.InvariantCulture) : null;

    static IEnumerable<BadgePart> CullingPart(int culling, ThemePalette palette) => culling switch
    {
        1 => [new("flag-fill", null, new SolidColorBrush(palette["primary"]))],
        2 => [new("flag-off", null, new SolidColorBrush(palette["error"]))],
        _ => [],
    };

    static readonly (string Icon, Func<AFile, bool> Has)[] MetaFlags =
    [
        ("tag", f => f.HasTags == true),
        ("bookmark", f => f.HasCollections == true),
        ("comment", f => !string.IsNullOrEmpty(f.Comments)),
    ];

    /// <summary>Tags, collections, comment and pending rotation share one badge.</summary>
    static IEnumerable<List<BadgePart>> MetaBadges(AFile file, int rotate)
    {
        var meta = MetaFlags.Where(m => m.Has(file)).Select(m => new BadgePart(m.Icon, null)).ToList();
        int rot = ((rotate % 360) + 360) % 360;
        if (rot > 0) meta.Add(new("rotate-right", null, null, rot));
        return meta.Count > 0 ? [meta] : [];
    }

    /// <summary>Bottom-left, in order: live or motion photo, RAW pair, video length, duplicate review.</summary>
    internal static List<List<BadgePart>> BottomBadges(AFile file, string? dedup)
    {
        BadgePart?[] parts = [LivePart(file), PairPart(file), DurationPart(file), DedupPart(dedup)];
        return parts.OfType<BadgePart>().Select(p => new List<BadgePart> { p }).ToList();
    }

    static BadgePart? LivePart(AFile file) => LiveKey(file) is { } key ? new("live-photo", Loc.Instance.Get(key)) : null;

    internal static string? LiveKey(AFile file) =>
        file.MediaSubtype == "live_photo" && !string.IsNullOrEmpty(file.LivePhotoVideoPath) ? "image_viewer.live"
        : file.MediaSubtype == "motion_photo" ? "image_viewer.motion"
        : null;

    static BadgePart? PairPart(AFile file) =>
        file.MediaSubtype == "raw_jpeg_pair" ? new(null, PairLabel(Fmt.FileExtension(file.LivePhotoVideoPath).ToLowerInvariant())) : null;

    internal static string PairLabel(string companionExtension) =>
        companionExtension is "heic" or "heif" or "hif" ? "RAW+HEIC" : "RAW+JPEG";

    static BadgePart? DurationPart(AFile file) =>
        file.FileType == 2 && file.Duration is { } duration ? new(null, Fmt.Duration(duration)) : null;

    static BadgePart? DedupPart(string? dedup) =>
        string.IsNullOrEmpty(dedup) ? null : new(null, dedup == "keep" ? "KEEP" : "DUP");

    /// <summary>Shared to Community: a cloud with the status (Queued, Uploading, Failed), or just the cloud once Live.</summary>
    static IEnumerable<List<BadgePart>> CommunityBadges(AFile file, ThemePalette palette) =>
        ShareStatusOf(file) is { } status
            ? [[new("cloud", ShareStatusText(status), new SolidColorBrush(palette[ShareStatusTone[status]]))]]
            : [];

    static readonly Dictionary<ShareStatus, string> ShareStatusTone = new()
    {
        [ShareStatus.Queued] = "info",
        [ShareStatus.Uploading] = "info",
        [ShareStatus.Live] = "success",
        [ShareStatus.Failed] = "error",
    };

    static ShareStatus? ShareStatusOf(AFile file) =>
        file.Id is { } id && Community.ShareQueue.Statuses.TryGetValue(id, out var share) ? share.Status : null;

    /// <summary>Live needs no words; the other states say where the Share is.</summary>
    static string? ShareStatusText(ShareStatus status) =>
        status == ShareStatus.Live ? null : Infrastructure.Loc.Instance.Get($"community.status_{status}");

    double DrawBadge(DrawingContext ctx, double x, double y, List<BadgePart> parts, IBrush background)
    {
        const double h = 20, pad = 5, iconSize = 14, gap = 2;
        double width = pad * 2;
        var texts = new List<FormattedText?>();
        foreach (var part in parts)
        {
            FormattedText? text = null;
            if (!string.IsNullOrEmpty(part.Text))
            {
                text = new FormattedText(part.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, BadgeFont, 10, BadgeText);
                width += text.Width;
            }
            if (part.Icon is not null) width += iconSize;
            if (part.Icon is not null && text is not null) width += gap;
            texts.Add(text);
        }
        width += gap * (parts.Count - 1);
        ctx.DrawRectangle(background, BadgeBorder, new RoundedRect(new Rect(x, y, width, h), h / 2));
        double cx = x + pad;
        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            if (part.Icon is not null)
            {
                DrawIcon(ctx, part.Icon, new Rect(cx, y + (h - iconSize) / 2, iconSize, iconSize), part.IconBrush ?? BadgeText, part.IconRotation);
                cx += iconSize + (texts[i] is not null ? gap : 0);
            }
            if (texts[i] is { } t)
            {
                ctx.DrawText(t, new Point(cx, y + (h - t.Height) / 2));
                cx += t.Width;
            }
            cx += gap;
        }
        return width;
    }

    public static void DrawIcon(DrawingContext ctx, string name, Rect rect, IBrush brush, double rotation = 0)
    {
        var data = IconData.Get(name);
        if (data is null) return;
        double scale = Math.Min(rect.Width / data.ViewBoxWidth, rect.Height / data.ViewBoxHeight);
        var m = Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(rect.X, rect.Y);
        if (rotation != 0)
        {
            var c = rect.Center;
            m = m * Matrix.CreateTranslation(-c.X, -c.Y) * Matrix.CreateRotation(rotation * Math.PI / 180) * Matrix.CreateTranslation(c.X, c.Y);
        }
        using (ctx.PushTransform(m))
        {
            foreach (var part in data.Parts)
            {
                var pen = part.Stroke ? new Pen(brush, part.StrokeWidth, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round) : null;
                ctx.DrawGeometry(part.Fill ? brush : null, pen, part.Geometry);
            }
        }
    }

    string ThumbnailBadgeText(AFile file)
    {
        switch (_ctx.ThumbnailBadge)
        {
            case 1:
                var ext = Fmt.FileExtension(file.Name).Trim();
                return ext.ToUpperInvariant();
            case 2:
                return string.IsNullOrEmpty(file.EIsoSpeed) ? "" : $"ISO {Fmt.CaptureSettingValue(file.EIsoSpeed)}";
            case 3:
                return Fmt.CaptureSettingValue(file.EExposureTime);
            case 4:
                var f = Fmt.CaptureSettingValue(file.EFNumber).Trim();
                return f.Length == 0 ? "" : f.StartsWith("f/", StringComparison.OrdinalIgnoreCase) ? f : $"f/{f}";
            case 5:
                return Fmt.CaptureSettingValue(file.EFocalLength);
            case 6:
                return Fmt.CaptureSettingValue(file.EExposureBias);
            default:
                return "";
        }
    }

    void DrawCheckbox(DrawingContext ctx, bool selected, Color primary)
    {
        var r = CheckboxRect;
        var palette = ThemeManager.Current;
        var rr = new RoundedRect(r, 4);
        if (selected)
        {
            ctx.DrawRectangle(new SolidColorBrush(primary, _ctx.IsContentActive ? 1 : 0.5), null, rr);
            var pen = new Pen(new SolidColorBrush(palette["primary-content"]), 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                g.BeginFigure(new Point(r.X + 5, r.Y + 10.5), false);
                g.LineTo(new Point(r.X + 8.5, r.Y + 14));
                g.LineTo(new Point(r.X + 15, r.Y + 6.5));
            }
            ctx.DrawGeometry(null, pen, geo);
        }
        else
        {
            ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)), new Pen(new SolidColorBrush(Color.FromArgb(0xB0, 255, 255, 255)), 1.5), rr);
        }
    }

    void DrawMoreButton(DrawingContext ctx, ThemePalette palette)
    {
        var r = MoreButtonRect;
        ctx.DrawRectangle(new SolidColorBrush(palette["base-300"], 0.3), null, new RoundedRect(r, Radius > 0 ? 6 : 0));
        DrawIcon(ctx, "more", r.Deflate(4), new SolidColorBrush(palette["base-content"], 0.8));
    }

    void DrawLabels(DrawingContext ctx, Rect image, bool selected, ThemePalette palette)
    {
        if (_ctx.LabelPrimary <= 0 && _ctx.LabelSecondary <= 0) return;
        var color = selected ? new SolidColorBrush(palette["primary"], _ctx.IsContentActive ? 1 : 0.5) : new SolidColorBrush(palette["base-content"], _hover ? 1 : 0.7);
        if (_textVersion != _item!.Version || Math.Abs(_textWidth - image.Width) > 0.5)
        {
            _textVersion = _item.Version;
            _textWidth = image.Width;
            _primaryText = MakeLabel(LabelText(_item.File, _ctx.LabelPrimary), 13, image.Width);
            _secondaryText = MakeLabel(LabelText(_item.File, _ctx.LabelSecondary), 12, image.Width);
        }
        double y = image.Bottom + 2;
        foreach (var text in new[] { _primaryText, _secondaryText })
        {
            if (text is null) continue;
            text.SetForegroundBrush(color);
            ctx.DrawText(text, new Point(image.X + (image.Width - text.Width) / 2, y));
            y += text.Height;
        }
    }

    static FormattedText? MakeLabel(string text, double size, double maxWidth)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size, Brushes.White)
        {
            MaxTextWidth = Math.Max(1, maxWidth),
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
        };
        return ft;
    }

    public static string LabelText(AFile file, int option) => option switch
    {
        1 => Fmt.ShortenFilename(file.Name),
        2 => Fmt.FileSize(file.Size),
        3 => Fmt.Dimension(file.Width, file.Height),
        4 => Fmt.Timestamp(file.TakenDate, Loc.Instance.Get("format.date_time")),
        5 => file.GeoName ?? "",
        6 => Fmt.CameraInfo(file.EMake, file.EModel),
        7 => file.ELensModel ?? "",
        8 => Fmt.CaptureSettings(file.EFocalLength, file.EExposureTime, file.EFNumber, file.EIsoSpeed, file.EExposureBias),
        _ => "",
    };
}
