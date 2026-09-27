using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Photo.Desktop.Controls;

/// <summary>A timeline marker: a date (year/month/day) or a group label at a row position.</summary>
public sealed record TimelineMarker(long Position, int? Year, int? Month, int? Date, string? Label);

/// <summary>
/// Gallery scrollbar with year / month markers (ScrollBar.vue). The thumb tracks the grid's pixel offset;
/// markers sit at their row position relative to the total, hovering shows the date and clicking selects it.
/// </summary>
public sealed class TimelineScrollBar : Control
{
    const double TrackWidth = 12, ArrowSize = 16, MinThumb = 30, MinLabelDistance = 12, MinTickDistance = 5;

    IReadOnlyList<TimelineMarker> _markers = [];
    long _total;
    double _offset, _extent, _viewport;
    long _selected = -1;
    double? _hoverY;
    bool _dragging;
    double _dragStartY, _dragStartThumb;

    /// <summary>Scroll to a pixel offset.</summary>
    public event Action<double>? ScrollRequested;
    /// <summary>A row index was chosen from the markers area.</summary>
    public event Action<long>? ItemSelected;

    public void SetMarkers(IReadOnlyList<TimelineMarker> markers, long total)
    {
        _markers = markers;
        _total = total;
        InvalidateMeasure();
        InvalidateVisual();
    }

    public void SetScroll(double offset, double extent, double viewport)
    {
        _offset = offset;
        _extent = extent;
        _viewport = viewport;
        InvalidateVisual();
    }

    public long SelectedIndex
    {
        get => _selected;
        set
        {
            _selected = value;
            InvalidateVisual();
        }
    }

    bool IsGrouping => _markers.Any(m => m.Label is not null);
    bool HasMarkers => _markers.Count > 0 && _total > 0;

    protected override Size MeasureOverride(Size availableSize) => new(HasMarkers ? (IsGrouping ? 40 : 56) : 18, 0);

    Rect Track => new(Bounds.Width - TrackWidth - 2, ArrowSize + 2, TrackWidth, Math.Max(0, Bounds.Height - 2 * ArrowSize - 4));
    bool Scrollable => _extent > _viewport + 1;

    Rect Thumb
    {
        get
        {
            var track = Track;
            if (!Scrollable) return new Rect(track.X, track.Y, TrackWidth, track.Height);
            double h = Math.Min(track.Height, Math.Max(MinThumb, track.Height * _viewport / _extent));
            double max = Math.Max(1, _extent - _viewport);
            double top = track.Y + (track.Height - h) * Math.Clamp(_offset / max, 0, 1);
            return new Rect(track.X, top, TrackWidth, h);
        }
    }

    IBrush Res(string key) => this.FindResource(key) as IBrush ?? Brushes.Gray;

    public override void Render(DrawingContext ctx)
    {
        var track = Track;
        // Page arrows.
        DrawArrow(ctx, new Point(Bounds.Width - TrackWidth / 2 - 2, ArrowSize / 2), up: true);
        DrawArrow(ctx, new Point(Bounds.Width - TrackWidth / 2 - 2, Bounds.Height - ArrowSize / 2), up: false);
        ctx.DrawRectangle(Res(Scrollable ? "Base200Brush" : "Base200_30Brush"), null, track, TrackWidth / 2, TrackWidth / 2);
        if (Scrollable) ctx.DrawRectangle(Res(_dragging ? "BaseContent50Brush" : "BaseContent30Brush"), null, Thumb, TrackWidth / 2, TrackWidth / 2);
        if (!HasMarkers) return;

        double right = track.X - 4, height = track.Height, top0 = track.Y;
        foreach (var marker in DisplayMarkers(height))
        {
            double y = top0 + marker.Pixel;
            if (marker.Label.Length > 0)
            {
                var text = new FormattedText(marker.Label, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default,
                    marker.IsYear ? 10 : 9, Res(marker.IsYear ? "BaseContent70Brush" : "BaseContent30Brush"));
                ctx.DrawText(text, new Point(right - text.Width, y - text.Height / 2));
            }
            else ctx.DrawRectangle(Res("BaseContent30Brush"), null, new Rect(right - (marker.IsLabelMarker ? 8 : 4), y - 0.5, marker.IsLabelMarker ? 8 : 4, 1));
        }
        if (_selected >= 0)
        {
            double y = top0 + Math.Min(height, _selected / (double)_total * height);
            ctx.DrawRectangle(Res("Primary50Brush"), null, new Rect(IsGrouping ? right - 16 : 4, y - 1, IsGrouping ? 16 : right - 4, 2), 1, 1);
        }
        if (_hoverY is { } hy)
        {
            long index = IndexAt(hy);
            double y = top0 + index / (double)_total * height;
            ctx.DrawRectangle(Res("BaseContent70Brush"), null, new Rect(IsGrouping ? right - 16 : 4, y - 1, IsGrouping ? 16 : right - 4, 2), 1, 1);
        }
    }

    void DrawArrow(DrawingContext ctx, Point c, bool up)
    {
        var pen = new Pen(Res(Scrollable ? "BaseContent50Brush" : "BaseContent30Brush"), 1.5) { LineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        double d = up ? -1 : 1;
        ctx.DrawLine(pen, new Point(c.X - 4, c.Y - 2 * d), new Point(c.X, c.Y + 2 * d));
        ctx.DrawLine(pen, new Point(c.X, c.Y + 2 * d), new Point(c.X + 4, c.Y - 2 * d));
    }

    sealed record Shown(string Label, double Pixel, bool IsYear, bool IsLabelMarker);

    /// <summary>Year labels first, then month labels / ticks that do not collide (displayMarkers).</summary>
    List<Shown> DisplayMarkers(double height)
    {
        var result = new List<Shown>();
        if (IsGrouping)
        {
            double lastTick = double.MinValue;
            foreach (var m in _markers)
            {
                double pixel = Math.Min(1, m.Position / (double)_total) * height;
                if (pixel - lastTick < MinTickDistance) continue;
                lastTick = pixel;
                result.Add(new Shown("", pixel, false, true));
            }
            return result;
        }
        var candidates = new List<(string Label, double Pixel, bool IsYear)>();
        int? lastYear = null, lastMonth = null;
        foreach (var m in _markers)
        {
            double pixel = Math.Min(1, m.Position / (double)_total) * height;
            if (m.Year is not null && m.Year != lastYear)
            {
                candidates.Add((m.Year == 0 ? "" : m.Year.ToString()!, pixel, true));
                lastYear = m.Year;
                lastMonth = m.Month;
            }
            else if (m.Month is not null && m.Month != lastMonth)
            {
                candidates.Add((m.Month.Value.ToString("00"), pixel, false));
                lastMonth = m.Month;
            }
        }
        var years = new List<double>();
        double lastYearPos = double.MinValue;
        foreach (var c in candidates.Where(c => c.IsYear))
        {
            if (c.Pixel - lastYearPos < MinLabelDistance) continue;
            years.Add(c.Pixel);
            lastYearPos = c.Pixel;
            result.Add(new Shown(c.Label, c.Pixel, true, false));
        }
        double lastLabel = double.MinValue;
        int next = 0;
        foreach (var c in candidates)
        {
            while (next < years.Count && years[next] <= c.Pixel) next++;
            if (c.IsYear)
            {
                if (years.Contains(c.Pixel)) lastLabel = c.Pixel;
                continue;
            }
            double nextYear = next < years.Count ? years[next] : double.MaxValue;
            if (c.Pixel - lastLabel >= MinLabelDistance && nextYear - c.Pixel >= MinLabelDistance)
            {
                lastLabel = c.Pixel;
                result.Add(new Shown(c.Label, c.Pixel, false, false));
            }
        }
        return result;
    }

    long IndexAt(double y)
    {
        var track = Track;
        double ratio = Math.Clamp((y - track.Y) / Math.Max(1, track.Height), 0, 1);
        return Math.Min((long)Math.Floor(ratio * _total), Math.Max(0, _total - 1));
    }

    TimelineMarker? MarkerFor(long index)
    {
        TimelineMarker? result = null;
        int lo = 0, hi = _markers.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (_markers[mid].Position <= index)
            {
                result = _markers[mid];
                lo = mid + 1;
            }
            else hi = mid - 1;
        }
        return result;
    }

    static string Format(TimelineMarker m)
    {
        if (m.Label is not null) return m.Label;
        if (m.Year is not > 0) return "";
        var s = m.Year.ToString();
        if (m.Month is { } month) s += $"-{month:00}";
        if (m.Date is { } date) s += $"-{date:00}";
        return s!;
    }

    // ---------------------------------------------------------------------------------
    // Interaction
    // ---------------------------------------------------------------------------------

    bool InMarkers(Point p) => HasMarkers && p.X < Track.X - 2;

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (_dragging)
        {
            var track = Track;
            var thumb = Thumb;
            double maxTop = track.Height - thumb.Height;
            if (maxTop <= 0) return;
            double top = Math.Clamp(_dragStartThumb + p.Y - _dragStartY, 0, maxTop);
            ScrollRequested?.Invoke(top / maxTop * (_extent - _viewport));
            return;
        }
        if (InMarkers(p))
        {
            _hoverY = p.Y;
            Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
            var marker = MarkerFor(IndexAt(p.Y));
            ToolTip.SetTip(this, marker is null ? null : Format(marker));
            ToolTip.SetIsOpen(this, marker is not null);
        }
        else
        {
            _hoverY = null;
            Cursor = new Cursor(StandardCursorType.Arrow);
            ToolTip.SetIsOpen(this, false);
        }
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hoverY = null;
        ToolTip.SetIsOpen(this, false);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var p = e.GetPosition(this);
        e.Handled = true;
        if (InMarkers(p))
        {
            ItemSelected?.Invoke(IndexAt(p.Y));
            return;
        }
        if (!Scrollable) return;
        if (p.Y < ArrowSize + 2)
        {
            ScrollRequested?.Invoke(Math.Max(0, _offset - _viewport * 0.9));
            return;
        }
        if (p.Y > Bounds.Height - ArrowSize - 2)
        {
            ScrollRequested?.Invoke(Math.Min(_extent - _viewport, _offset + _viewport * 0.9));
            return;
        }
        var thumb = Thumb;
        if (!thumb.Contains(p))
        {
            // Jump so the thumb centers on the click.
            var track = Track;
            double maxTop = track.Height - thumb.Height;
            double top = Math.Clamp(p.Y - track.Y - thumb.Height / 2, 0, maxTop);
            ScrollRequested?.Invoke(maxTop <= 0 ? 0 : top / maxTop * (_extent - _viewport));
            thumb = Thumb;
        }
        _dragging = true;
        _dragStartY = p.Y;
        _dragStartThumb = Thumb.Y - Track.Y;
        e.Pointer.Capture(this);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragging) return;
        _dragging = false;
        e.Pointer.Capture(null);
        InvalidateVisual();
    }
}
