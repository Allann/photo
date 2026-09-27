using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Photo.Desktop.Controls;

/// <summary>
/// Image editor canvas (ImageEditor.vue preview + crop box). Shows the adjusted image with 90° rotation, flips and
/// a straighten angle; in crop mode an interactive crop rectangle (full-resolution pixels of the straightened
/// bounding box, the space the backend crops in).
/// </summary>
public sealed class EditorCanvas : Control
{
    const double Padding = 24, Handle = 10, MinCrop = 16;

    Bitmap? _image, _original;
    double _fullW, _fullH;          // oriented full-resolution size
    int _rotate;
    bool _flipX, _flipY;
    double _angle;
    Rect _crop;                      // in bbox pixel space
    bool _cropMode, _cropApplied;
    double _aspect;                  // 0 = free
    bool _compare;
    string _drag = "";
    Point _dragStart;
    Rect _dragCrop;

    public event Action? CropChanged;
    /// <summary>Double-click inside the crop box confirms it.</summary>
    public event Action? CropConfirmed;

    public EditorCanvas() => ClipToBounds = true;

    public void SetImage(Bitmap? adjusted, Bitmap? original, double fullWidth, double fullHeight)
    {
        bool sizeChanged = fullWidth != _fullW || fullHeight != _fullH;
        _image = adjusted;
        _original = original;
        _fullW = fullWidth;
        _fullH = fullHeight;
        if (sizeChanged) ResetCrop();
        InvalidateVisual();
    }

    public void SetAdjusted(Bitmap? adjusted)
    {
        _image = adjusted;
        InvalidateVisual();
    }

    public int Rotate { get => _rotate; set { _rotate = ((value % 360) + 360) % 360; ResetCrop(); InvalidateVisual(); } }
    public bool FlipX { get => _flipX; set { _flipX = value; InvalidateVisual(); } }
    public bool FlipY { get => _flipY; set { _flipY = value; InvalidateVisual(); } }
    public bool Compare { get => _compare; set { _compare = value; InvalidateVisual(); } }

    /// <summary>Straighten angle in degrees (−45…45).</summary>
    public double Angle
    {
        get => _angle;
        set
        {
            _angle = value;
            ClampCrop();
            InvalidateVisual();
            CropChanged?.Invoke();
        }
    }

    public bool CropMode
    {
        get => _cropMode;
        set
        {
            _cropMode = value;
            if (value && !_cropApplied) ResetCrop();
            InvalidateVisual();
        }
    }

    public bool CropApplied
    {
        get => _cropApplied;
        set
        {
            _cropApplied = value;
            InvalidateVisual();
        }
    }

    /// <summary>Crop aspect ratio (width / height), 0 for free.</summary>
    public double Aspect
    {
        get => _aspect;
        set
        {
            _aspect = value;
            ResetCrop();
            InvalidateVisual();
        }
    }

    public Rect Crop => _crop;

    bool Swapped => _rotate is 90 or 270;
    double RotW => Swapped ? _fullH : _fullW;
    double RotH => Swapped ? _fullW : _fullH;

    /// <summary>Size of the straightened bounding box (the backend's crop space).</summary>
    public Size BoxSize
    {
        get
        {
            double a = Math.Abs(_angle * Math.PI / 180);
            return new Size(Math.Ceiling(RotW * Math.Cos(a) + RotH * Math.Sin(a)), Math.Ceiling(RotW * Math.Sin(a) + RotH * Math.Cos(a)));
        }
    }

    /// <summary>The output size: the crop when applied, otherwise the straightened box.</summary>
    public Size OutputSize => _cropApplied && _crop.Width > 0 ? _crop.Size : (_angle == 0 ? new Size(RotW, RotH) : BoxSize);

    public void ResetCrop()
    {
        var box = BoxSize;
        if (box.Width <= 0 || box.Height <= 0)
        {
            _crop = default;
            return;
        }
        // Largest centered rectangle with the aspect ratio (or the whole image) inside the box.
        double w = RotW, h = RotH;
        if (_aspect > 0)
        {
            if (w / h > _aspect) w = h * _aspect;
            else h = w / _aspect;
        }
        _crop = new Rect((box.Width - w) / 2, (box.Height - h) / 2, w, h);
        CropChanged?.Invoke();
    }

    void ClampCrop()
    {
        var box = BoxSize;
        double w = Math.Min(_crop.Width, box.Width), h = Math.Min(_crop.Height, box.Height);
        double x = Math.Clamp(_crop.X, 0, box.Width - w), y = Math.Clamp(_crop.Y, 0, box.Height - h);
        _crop = new Rect(x, y, w, h);
    }

    // ---------------------------------------------------------------------------------
    // Layout: which area is shown and at what scale
    // ---------------------------------------------------------------------------------

    Rect ShownArea
    {
        get
        {
            var box = BoxSize;
            if (_cropApplied && !_cropMode && _crop.Width > 0) return _crop;
            return new Rect(box);
        }
    }

    double ViewScale
    {
        get
        {
            var area = ShownArea;
            if (area.Width <= 0 || area.Height <= 0) return 1;
            return Math.Min((Bounds.Width - 2 * Padding) / area.Width, (Bounds.Height - 2 * Padding) / area.Height);
        }
    }

    Point Origin
    {
        get
        {
            var area = ShownArea;
            double s = ViewScale;
            return new Point((Bounds.Width - area.Width * s) / 2 - area.X * s, (Bounds.Height - area.Height * s) / 2 - area.Y * s);
        }
    }

    Rect ToView(Rect boxRect)
    {
        double s = ViewScale;
        var o = Origin;
        return new Rect(o.X + boxRect.X * s, o.Y + boxRect.Y * s, boxRect.Width * s, boxRect.Height * s);
    }

    // ---------------------------------------------------------------------------------
    // Rendering
    // ---------------------------------------------------------------------------------

    public override void Render(DrawingContext ctx)
    {
        if (_image is null || _fullW <= 0) return;
        var box = BoxSize;
        double s = ViewScale;
        var o = Origin;
        var center = new Point(o.X + box.Width / 2 * s, o.Y + box.Height / 2 * s);
        var matrix = Matrix.CreateScale(_flipX ? -1 : 1, _flipY ? -1 : 1)
                     * Matrix.CreateRotation(_rotate * Math.PI / 180)
                     * Matrix.CreateRotation(_angle * Math.PI / 180)
                     * Matrix.CreateScale(s, s)
                     * Matrix.CreateTranslation(center.X, center.Y);
        var clip = _cropApplied && !_cropMode ? ToView(_crop) : new Rect(Bounds.Size);
        using (ctx.PushClip(clip))
        {
            if (_compare && _original is not null)
            {
                double mid = Bounds.Width / 2;
                using (ctx.PushClip(new Rect(0, 0, mid, Bounds.Height))) DrawImage(ctx, _original, matrix);
                using (ctx.PushClip(new Rect(mid, 0, Bounds.Width - mid, Bounds.Height))) DrawImage(ctx, _image, matrix);
                ctx.DrawLine(new Pen(Brushes.White, 1.5), new Point(mid, 0), new Point(mid, Bounds.Height));
            }
            else DrawImage(ctx, _image, matrix);
        }
        if (!_cropMode) return;

        // Mask outside the crop box, outline, thirds grid and handles.
        var view = ToView(_crop);
        var mask = new SolidColorBrush(Color.FromArgb(170, 20, 20, 24));
        ctx.FillRectangle(mask, new Rect(0, 0, Bounds.Width, view.Top));
        ctx.FillRectangle(mask, new Rect(0, view.Bottom, Bounds.Width, Bounds.Height - view.Bottom));
        ctx.FillRectangle(mask, new Rect(0, view.Top, view.Left, view.Height));
        ctx.FillRectangle(mask, new Rect(view.Right, view.Top, Bounds.Width - view.Right, view.Height));
        var line = new Pen(new SolidColorBrush(Color.FromArgb(110, 255, 255, 255)), 1);
        for (int i = 1; i < 3; i++)
        {
            ctx.DrawLine(line, new Point(view.Left + view.Width * i / 3, view.Top), new Point(view.Left + view.Width * i / 3, view.Bottom));
            ctx.DrawLine(line, new Point(view.Left, view.Top + view.Height * i / 3), new Point(view.Right, view.Top + view.Height * i / 3));
        }
        ctx.DrawRectangle(null, new Pen(Brushes.White, 1), view);
        foreach (var (_, p) in Handles(view))
            ctx.DrawRectangle(Brushes.White, new Pen(Brushes.Black, 1), new Rect(p.X - Handle / 2, p.Y - Handle / 2, Handle, Handle));
        if (_drag.Length > 0)
        {
            var text = new FormattedText($"{Math.Round(_crop.Width)} x {Math.Round(_crop.Height)}", System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Typeface.Default, 12, Brushes.White);
            var bg = new Rect(view.Center.X - text.Width / 2 - 6, view.Center.Y - text.Height / 2 - 3, text.Width + 12, text.Height + 6);
            ctx.FillRectangle(new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)), bg, 4);
            ctx.DrawText(text, new Point(bg.X + 6, bg.Y + 3));
        }
    }

    void DrawImage(DrawingContext ctx, Bitmap bitmap, Matrix matrix)
    {
        using (ctx.PushTransform(matrix))
        using (ctx.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
            ctx.DrawImage(bitmap, new Rect(bitmap.Size), new Rect(-_fullW / 2, -_fullH / 2, _fullW, _fullH));
    }

    static IEnumerable<(string Name, Point Point)> Handles(Rect r)
    {
        yield return ("nw", r.TopLeft);
        yield return ("n", new Point(r.Center.X, r.Top));
        yield return ("ne", r.TopRight);
        yield return ("e", new Point(r.Right, r.Center.Y));
        yield return ("se", r.BottomRight);
        yield return ("s", new Point(r.Center.X, r.Bottom));
        yield return ("sw", r.BottomLeft);
        yield return ("w", new Point(r.Left, r.Center.Y));
    }

    // ---------------------------------------------------------------------------------
    // Crop interaction
    // ---------------------------------------------------------------------------------

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (!_cropMode) return;
        if (_drag.Length == 0)
        {
            var view = ToView(_crop);
            var hit = Handles(view).FirstOrDefault(h => Math.Abs(h.Point.X - p.X) <= Handle && Math.Abs(h.Point.Y - p.Y) <= Handle).Name;
            Cursor = new Cursor(hit switch
            {
                "nw" or "se" => StandardCursorType.TopLeftCorner,
                "ne" or "sw" => StandardCursorType.TopRightCorner,
                "n" or "s" => StandardCursorType.SizeNorthSouth,
                "e" or "w" => StandardCursorType.SizeWestEast,
                _ => view.Contains(p) ? StandardCursorType.SizeAll : StandardCursorType.Arrow,
            });
            return;
        }
        double s = ViewScale;
        double dx = (p.X - _dragStart.X) / s, dy = (p.Y - _dragStart.Y) / s;
        var box = BoxSize;
        var r = _dragCrop;
        if (_drag == "move")
        {
            _crop = new Rect(Math.Clamp(r.X + dx, 0, box.Width - r.Width), Math.Clamp(r.Y + dy, 0, box.Height - r.Height), r.Width, r.Height);
        }
        else
        {
            double left = r.Left, top = r.Top, right = r.Right, bottom = r.Bottom;
            if (_drag.Contains('w')) left = Math.Clamp(r.Left + dx, 0, right - MinCrop);
            if (_drag.Contains('e')) right = Math.Clamp(r.Right + dx, left + MinCrop, box.Width);
            if (_drag.Contains('n')) top = Math.Clamp(r.Top + dy, 0, bottom - MinCrop);
            if (_drag.Contains('s')) bottom = Math.Clamp(r.Bottom + dy, top + MinCrop, box.Height);
            if (_aspect > 0)
            {
                double w = right - left, h = bottom - top;
                if (_drag is "n" or "s") w = h * _aspect;
                else if (_drag is "e" or "w") h = w / _aspect;
                else if (w / h > _aspect) w = h * _aspect;
                else h = w / _aspect;
                if (_drag.Contains('w')) left = right - w; else right = left + w;
                if (_drag.Contains('n')) top = bottom - h; else bottom = top + h;
                if (_drag is "n" or "s")
                {
                    double cx = r.Center.X;
                    left = cx - w / 2;
                    right = cx + w / 2;
                }
                if (_drag is "e" or "w")
                {
                    double cy = r.Center.Y;
                    top = cy - h / 2;
                    bottom = cy + h / 2;
                }
                if (left < 0 || top < 0 || right > box.Width || bottom > box.Height) return;
            }
            _crop = new Rect(new Point(left, top), new Point(right, bottom));
        }
        InvalidateVisual();
        CropChanged?.Invoke();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!_cropMode || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var p = e.GetPosition(this);
        var view = ToView(_crop);
        if (e.ClickCount == 2 && view.Contains(p))
        {
            CropConfirmed?.Invoke();
            return;
        }
        var hit = Handles(view).FirstOrDefault(h => Math.Abs(h.Point.X - p.X) <= Handle && Math.Abs(h.Point.Y - p.Y) <= Handle).Name;
        _drag = hit ?? (view.Contains(p) ? "move" : "");
        if (_drag.Length == 0) return;
        _dragStart = p;
        _dragCrop = _crop;
        e.Pointer.Capture(this);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag.Length == 0) return;
        _drag = "";
        e.Pointer.Capture(null);
        _crop = new Rect(Math.Round(_crop.X), Math.Round(_crop.Y), Math.Round(_crop.Width), Math.Round(_crop.Height));
        InvalidateVisual();
        CropChanged?.Invoke();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        InvalidateVisual();
    }
}
