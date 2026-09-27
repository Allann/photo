using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Photo.Desktop.Services;

namespace Photo.Desktop.Controls;

/// <summary>
/// Zoomable / pannable image (Image.vue). Draws <see cref="Source"/> into a logical image of <see cref="ImageSize"/>
/// (so a thumbnail can stand in while the full image loads), applying EXIF orientation and the user rotation.
/// </summary>
public sealed class ZoomImage : Control
{
    public const double MinScale = 0.1, MaxScale = 10;

    Bitmap? _source;
    int _orientation = 1;
    int _rotate;
    Size _imageSize;
    double _scale = 1;
    Vector _offset;      // image center relative to the control center
    bool _zoomFit = true;
    bool _dragging;
    Point _dragStart;
    Vector _dragOffset;

    IReadOnlyList<Rect> _faces = [];

    /// <summary>Face boxes in image pixels (after orientation) drawn as corner brackets.</summary>
    public IReadOnlyList<Rect> Faces
    {
        get => _faces;
        set
        {
            _faces = value;
            InvalidateVisual();
        }
    }

    public event Action<double>? ScaleChanged;
    public event Action<bool>? ZoomFitChanged;
    /// <summary>Mouse wheel navigation (mouseWheelMode 0): true = next.</summary>
    public event Action<bool>? NavigateRequested;

    public ZoomImage()
    {
        ClipToBounds = true;
        Focusable = false;
        Cursor = new Cursor(StandardCursorType.Arrow);
    }

    public Bitmap? Source => _source;
    public double Scale => _scale;
    /// <summary>Scale in device pixels (what the UI shows as a percentage).</summary>
    public double DisplayScale => _scale * (TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);

    /// <summary>Show a bitmap. <paramref name="logicalSize"/> is the full-image size in pixels after orientation (defaults to the bitmap).</summary>
    public void SetSource(Bitmap? bitmap, int orientation = 1, Size? logicalSize = null, bool keepView = false)
    {
        _source = bitmap;
        _orientation = orientation is >= 1 and <= 8 ? orientation : 1;
        var size = logicalSize ?? (bitmap is null ? default : OrientedSize(bitmap.Size, _orientation));
        bool sizeChanged = size != _imageSize;
        _imageSize = size;
        if (!keepView || sizeChanged && _zoomFit) ResetView();
        else if (sizeChanged) ClampOffset();
        InvalidateVisual();
    }

    public int Rotate
    {
        get => _rotate;
        set
        {
            if (_rotate == value) return;
            _rotate = value;
            if (_zoomFit) Fit();
            InvalidateVisual();
        }
    }

    public bool ZoomFit
    {
        get => _zoomFit;
        set
        {
            if (value == _zoomFit && (!value || Math.Abs(_scale - FitScale()) < 1e-6)) return;
            if (value) Fit();
            else ZoomActual();
        }
    }

    static Size OrientedSize(Size s, int orientation) => orientation >= 5 ? new Size(s.Height, s.Width) : s;

    bool Swapped => ((_rotate % 180) + 180) % 180 == 90;
    Size RotatedSize => Swapped ? new Size(_imageSize.Height, _imageSize.Width) : _imageSize;

    double FitScale()
    {
        var r = RotatedSize;
        if (r.Width <= 0 || r.Height <= 0 || Bounds.Width <= 0 || Bounds.Height <= 0) return 1;
        return Math.Clamp(Math.Min(Bounds.Width / r.Width, Bounds.Height / r.Height), MinScale / 10, MaxScale);
    }

    double RenderScale => TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
    double ActualScale => 1 / RenderScale;

    void ResetView()
    {
        if (_zoomFit) Fit();
        else
        {
            _offset = default;
            SetScale(ActualScale);
        }
    }

    public void Fit()
    {
        _offset = default;
        SetScale(FitScale());
        SetZoomFit(true);
    }

    public void ZoomActual() => ZoomAt(new Point(Bounds.Width / 2, Bounds.Height / 2), ActualScale);
    public void ZoomIn() => ZoomAt(new Point(Bounds.Width / 2, Bounds.Height / 2), Math.Min(_scale * 2, MaxScale));
    public void ZoomOut() => ZoomAt(new Point(Bounds.Width / 2, Bounds.Height / 2), Math.Max(_scale / 2, MinScale));

    public void ZoomAt(Point p, double newScale)
    {
        newScale = Math.Clamp(newScale, MinScale, MaxScale);
        if (Math.Abs(newScale - _scale) < 1e-9) return;
        // Keep the image point under the cursor fixed.
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var rel = p - center - _offset;
        _offset += rel - rel * (newScale / _scale);
        SetScale(newScale);
        ClampOffset();
        SetZoomFit(Math.Abs(newScale - FitScale()) < 1e-6 && _offset == default);
        InvalidateVisual();
    }

    void SetScale(double scale)
    {
        _scale = scale;
        Cursor = new Cursor(CanPan ? StandardCursorType.SizeAll : StandardCursorType.Arrow);
        ScaleChanged?.Invoke(DisplayScale);
        InvalidateVisual();
    }

    void SetZoomFit(bool value)
    {
        if (_zoomFit == value) return;
        _zoomFit = value;
        ZoomFitChanged?.Invoke(value);
    }

    bool CanPan => RotatedSize.Width * _scale > Bounds.Width + 0.5 || RotatedSize.Height * _scale > Bounds.Height + 0.5;

    void ClampOffset()
    {
        var r = RotatedSize;
        double maxX = Math.Max(0, (r.Width * _scale - Bounds.Width) / 2);
        double maxY = Math.Max(0, (r.Height * _scale - Bounds.Height) / 2);
        _offset = new Vector(Math.Clamp(_offset.X, -maxX, maxX), Math.Clamp(_offset.Y, -maxY, maxY));
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (_zoomFit) Fit();
        else ClampOffset();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed) return;
        if (NavigatorHit(point.Position))
        {
            _navDragging = true;
            PanToNavigator(point.Position);
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }
        if (e.ClickCount == 2)
        {
            ZoomFit = !_zoomFit;
            e.Handled = true;
            return;
        }
        if (!CanPan) return;
        _dragging = true;
        _dragStart = point.Position;
        _dragOffset = _offset;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_navDragging)
        {
            PanToNavigator(e.GetPosition(this));
            return;
        }
        if (!_dragging) return;
        _offset = _dragOffset + (e.GetPosition(this) - _dragStart);
        ClampOffset();
        SetZoomFit(false);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_navDragging)
        {
            _navDragging = false;
            e.Pointer.Capture(null);
            return;
        }
        if (!_dragging) return;
        _dragging = false;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_source is null) return;
        e.Handled = true;
        bool ctrl = (e.KeyModifiers & KeyModifiers.Control) != 0;
        bool zoom = ctrl || UiSettings.Instance.Settings.MouseWheelMode == 1 || e.Delta.X != 0;
        if (!zoom)
        {
            NavigateRequested?.Invoke(e.Delta.Y < 0);
            return;
        }
        double factor = Math.Pow(1.1, e.Delta.Y);
        ZoomAt(e.GetPosition(this), _scale * factor);
    }

    public override void Render(DrawingContext ctx)
    {
        if (_source is null || _imageSize.Width <= 0) return;
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2) + _offset;
        // Logical (oriented) image drawn centered at the origin, then user rotation, scale and translation.
        var matrix = Matrix.CreateRotation(Math.PI * _rotate / 180) * Matrix.CreateScale(_scale, _scale) * Matrix.CreateTranslation(center.X, center.Y);
        using (ctx.PushTransform(matrix))
        using (ctx.PushTransform(OrientationMatrix()))
        {
            var src = _source.Size;
            var dest = new Rect(-src.Width / 2, -src.Height / 2, src.Width, src.Height);
            // Stretch the source over the logical size (thumbnail placeholders are smaller than the image).
            var stored = _orientation >= 5 ? new Size(_imageSize.Height, _imageSize.Width) : _imageSize;
            double sx = stored.Width / Math.Max(1, src.Width), sy = stored.Height / Math.Max(1, src.Height);
            using (ctx.PushTransform(Matrix.CreateScale(sx, sy)))
            {
                // Pixel-peeping (zoomed well past 1:1) shows crisp pixels; fitting always smooths like the browser did.
                var options = !_zoomFit && _scale * sx * RenderScale >= 4 ? BitmapInterpolationMode.None : BitmapInterpolationMode.HighQuality;
                using (ctx.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = options }))
                    ctx.DrawImage(_source, new Rect(src), dest);
            }
        }
        DrawFaces(ctx, center);
        DrawNavigator(ctx);
    }

    // ---------------------------------------------------------------------------------
    // Navigator (Image.vue nav box): thumbnail of the whole image with the visible region
    // ---------------------------------------------------------------------------------

    bool _navDragging;

    bool ShowNavigator
    {
        get
        {
            if (_source is null || _imageSize.Width <= 0) return false;
            int mode = UiSettings.Instance.Settings.NavigatorViewMode;
            if (mode == 2) return false;
            return mode == 1 || CanPan;
        }
    }

    /// <summary>Navigator box in view coordinates and its scale (navigator px per image px).</summary>
    (Rect Box, double Scale) Navigator
    {
        get
        {
            var r = RotatedSize;
            double max = Math.Clamp(UiSettings.Instance.Settings.NavigatorViewSize, 120, 400);
            double s = Math.Min(max / r.Width, max / r.Height);
            var size = new Size(r.Width * s, r.Height * s);
            return (new Rect(Bounds.Width - size.Width - 16, Bounds.Height - size.Height - 16, size.Width, size.Height), s);
        }
    }

    void DrawNavigator(DrawingContext ctx)
    {
        if (!ShowNavigator) return;
        var (box, s) = Navigator;
        ctx.DrawRectangle(Brushes.Black, new Pen(Brushes.White, 1), box.Inflate(1), 0, 0, new BoxShadows(BoxShadow.Parse("0 4 12 0 #80000000")));
        var matrix = Matrix.CreateRotation(Math.PI * _rotate / 180) * Matrix.CreateScale(s, s) * Matrix.CreateTranslation(box.Center.X, box.Center.Y);
        using (ctx.PushClip(box))
        using (ctx.PushTransform(matrix))
        using (ctx.PushTransform(OrientationMatrix()))
        {
            var src = _source!.Size;
            var stored = _orientation >= 5 ? new Size(_imageSize.Height, _imageSize.Width) : _imageSize;
            ctx.DrawImage(_source, new Rect(src), new Rect(-stored.Width / 2, -stored.Height / 2, stored.Width, stored.Height));
        }
        // Visible region: the viewport mapped back into image space.
        var r = RotatedSize;
        double vw = Bounds.Width / _scale, vh = Bounds.Height / _scale;
        double cx = r.Width / 2 - _offset.X / _scale, cy = r.Height / 2 - _offset.Y / _scale;
        var view = new Rect(box.X + (cx - vw / 2) * s, box.Y + (cy - vh / 2) * s, vw * s, vh * s).Intersect(box);
        var accent = this.FindResource("PrimaryBrush") as IBrush ?? Brushes.DodgerBlue;
        ctx.DrawRectangle(null, new Pen(accent, 2), view);
    }

    bool NavigatorHit(Point p) => ShowNavigator && Navigator.Box.Contains(p);

    void PanToNavigator(Point p)
    {
        var (box, s) = Navigator;
        var r = RotatedSize;
        double ix = Math.Clamp((p.X - box.X) / s, 0, r.Width), iy = Math.Clamp((p.Y - box.Y) / s, 0, r.Height);
        _offset = new Vector((r.Width / 2 - ix) * _scale, (r.Height / 2 - iy) * _scale);
        ClampOffset();
        SetZoomFit(false);
        InvalidateVisual();
    }

    void DrawFaces(DrawingContext ctx, Point center)
    {
        if (_faces.Count == 0 || _dragging) return;
        var matrix = Matrix.CreateTranslation(-_imageSize.Width / 2, -_imageSize.Height / 2) * Matrix.CreateRotation(Math.PI * _rotate / 180)
                     * Matrix.CreateScale(_scale, _scale) * Matrix.CreateTranslation(center.X, center.Y);
        var brush = this.FindResource("SecondaryBrush") as IBrush ?? Brushes.Orange;
        var pen = new Pen(brush, 2) { LineCap = PenLineCap.Round };
        using (ctx.PushTransform(matrix))
        {
            foreach (var f in _faces)
            {
                double lx = f.Width / 8, ly = f.Height / 8;
                var penScaled = new Pen(brush, 2 / _scale) { LineCap = PenLineCap.Round };
                void L(Point a, Point b) => ctx.DrawLine(penScaled, a, b);
                L(f.TopLeft, f.TopLeft + new Vector(lx, 0)); L(f.TopLeft, f.TopLeft + new Vector(0, ly));
                L(f.TopRight, f.TopRight - new Vector(lx, 0)); L(f.TopRight, f.TopRight + new Vector(0, ly));
                L(f.BottomLeft, f.BottomLeft + new Vector(lx, 0)); L(f.BottomLeft, f.BottomLeft - new Vector(0, ly));
                L(f.BottomRight, f.BottomRight - new Vector(lx, 0)); L(f.BottomRight, f.BottomRight - new Vector(0, ly));
            }
        }
        _ = pen;
    }

    /// <summary>Maps stored pixels to display orientation (EXIF 1–8), around the origin.</summary>
    Matrix OrientationMatrix() => _orientation switch
    {
        2 => Matrix.CreateScale(-1, 1),
        3 => Matrix.CreateRotation(Math.PI),
        4 => Matrix.CreateScale(1, -1),
        5 => Matrix.CreateRotation(Math.PI / 2) * Matrix.CreateScale(-1, 1),
        6 => Matrix.CreateRotation(Math.PI / 2),
        7 => Matrix.CreateRotation(-Math.PI / 2) * Matrix.CreateScale(-1, 1),
        8 => Matrix.CreateRotation(-Math.PI / 2),
        _ => Matrix.Identity,
    };
}
