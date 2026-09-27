using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace Photo.Desktop.Controls;

/// <summary>Supplies rows (group headers and items) and their cells to a <see cref="VirtualGrid"/>.</summary>
public interface IVirtualGridSource
{
    int RowCount { get; }
    bool IsGroupRow(int row);
    /// <summary>Width / height of the item (1 when unknown). Used by justified, masonry and filmstrip layouts.</summary>
    double AspectRatio(int row);
    Control CreateCell(bool isGroup);
    void BindCell(Control cell, int row);
    void UnbindCell(Control cell);
}

/// <summary>
/// Virtualizing gallery panel (GridView.vue + VirtualScroll.vue). Only visible rows get a cell;
/// cells are recycled per kind. Layout depends on <see cref="Style"/>, <see cref="ItemSize"/>,
/// grouping and filmstrip orientation. Scrolling is internal (wheel/keyboard/external scrollbar).
/// </summary>
public sealed class VirtualGrid : Panel
{
    public static readonly StyledProperty<GridStyle> StyleProperty =
        AvaloniaProperty.Register<VirtualGrid, GridStyle>(nameof(Style));
    public static readonly StyledProperty<double> ItemSizeProperty =
        AvaloniaProperty.Register<VirtualGrid, double>(nameof(ItemSize), 160);
    public static readonly StyledProperty<double> LabelHeightProperty =
        AvaloniaProperty.Register<VirtualGrid, double>(nameof(LabelHeight), 34);
    public static readonly StyledProperty<bool> IsFilmstripProperty =
        AvaloniaProperty.Register<VirtualGrid, bool>(nameof(IsFilmstrip));
    public static readonly StyledProperty<bool> IsVerticalFilmstripProperty =
        AvaloniaProperty.Register<VirtualGrid, bool>(nameof(IsVerticalFilmstrip));
    public static readonly DirectProperty<VirtualGrid, double> OffsetProperty =
        AvaloniaProperty.RegisterDirect<VirtualGrid, double>(nameof(Offset), o => o.Offset, (o, v) => o.Offset = v);
    public static readonly DirectProperty<VirtualGrid, double> ExtentProperty =
        AvaloniaProperty.RegisterDirect<VirtualGrid, double>(nameof(Extent), o => o.Extent);
    public static readonly DirectProperty<VirtualGrid, double> ViewportProperty =
        AvaloniaProperty.RegisterDirect<VirtualGrid, double>(nameof(Viewport), o => o.Viewport);

    public const double GroupHeaderHeight = 40;
    const double Gap = 8;
    const int Buffer = 2;

    IVirtualGridSource? _source;
    readonly Dictionary<int, Control> _realized = new();
    readonly Stack<Control> _itemPool = new();
    readonly Stack<Control> _groupPool = new();

    // Layout state.
    bool _fixed;              // uniform cells (card/tile without groups)
    double _cellW, _cellH;    // fixed-mode cell size
    int _columns = 1;
    double _originX;          // fixed-mode horizontal centering
    Rect[] _boxes = [];       // geometry-mode boxes, indexed by row
    double _offset, _extent, _viewport;
    Size _lastSize;
    bool _layoutDirty = true;

    public event Action<int, int>? VisibleRangeChanged;
    int _lastFirst = -1, _lastLast = -1;

    public VirtualGrid()
    {
        ClipToBounds = true;
        Background = global::Avalonia.Media.Brushes.Transparent;
    }

    public GridStyle Style { get => GetValue(StyleProperty); set => SetValue(StyleProperty, value); }
    public double ItemSize { get => GetValue(ItemSizeProperty); set => SetValue(ItemSizeProperty, value); }
    public double LabelHeight { get => GetValue(LabelHeightProperty); set => SetValue(LabelHeightProperty, value); }
    public bool IsFilmstrip { get => GetValue(IsFilmstripProperty); set => SetValue(IsFilmstripProperty, value); }
    public bool IsVerticalFilmstrip { get => GetValue(IsVerticalFilmstripProperty); set => SetValue(IsVerticalFilmstripProperty, value); }

    bool Horizontal => IsFilmstrip && !IsVerticalFilmstrip;

    public double Offset
    {
        get => _offset;
        set
        {
            var clamped = Math.Clamp(value, 0, Math.Max(0, _extent - _viewport));
            if (double.IsNaN(clamped) || Math.Abs(clamped - _offset) < 0.01) return;
            SetAndRaise(OffsetProperty, ref _offset, clamped);
            Realize();
        }
    }

    public double Extent => _extent;
    public double Viewport => _viewport;
    public int Columns => _fixed ? _columns : 1;

    public IVirtualGridSource? Source
    {
        get => _source;
        set
        {
            if (_source == value) return;
            RecycleAll();
            _source = value;
            Invalidate(resetOffset: true);
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StyleProperty || change.Property == ItemSizeProperty || change.Property == LabelHeightProperty
            || change.Property == IsFilmstripProperty || change.Property == IsVerticalFilmstripProperty)
        {
            Invalidate();
        }
    }

    /// <summary>Rows or their metadata changed: recompute layout and rebind visible cells.</summary>
    public void Invalidate(bool resetOffset = false)
    {
        _layoutDirty = true;
        if (resetOffset) SetAndRaise(OffsetProperty, ref _offset, 0);
        foreach (var (_, cell) in _realized) Unbind(cell);
        _realized.Clear();
        InvalidateArrange();
    }

    /// <summary>Metadata of loaded rows changed (aspect ratios): re-layout without dropping cells.</summary>
    public void InvalidateGeometry()
    {
        if (_fixed) return;
        _layoutDirty = true;
        InvalidateArrange();
    }

    /// <summary>Re-run <see cref="IVirtualGridSource.BindCell"/> on visible cells (row content changed).</summary>
    public void RefreshVisible()
    {
        if (_source is null) return;
        foreach (var (row, cell) in _realized)
        {
            if (row < _source.RowCount) _source.BindCell(cell, row);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children)
            if (child.IsVisible) child.Measure(child.DesiredSize == default ? availableSize : child.Bounds.Size);
        return new Size(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? 0 : availableSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (finalSize != _lastSize)
        {
            _lastSize = finalSize;
            _layoutDirty = true;
        }
        if (_layoutDirty) ComputeLayout(finalSize);
        RealizeCore(finalSize);
        foreach (var (row, cell) in _realized)
        {
            var box = BoxOf(row);
            var rect = Horizontal ? new Rect(box.X - _offset, box.Y, box.Width, box.Height) : new Rect(box.X, box.Y - _offset, box.Width, box.Height);
            cell.Measure(rect.Size);
            cell.Arrange(rect);
        }
        return finalSize;
    }

    void ComputeLayout(Size size)
    {
        _layoutDirty = false;
        int count = _source?.RowCount ?? 0;
        double width = size.Width, height = size.Height;
        bool hasGroups = !IsFilmstrip && count > 0 && HasGroupRows();
        double item = ItemSize;
        bool geometryStyle = Style is GridStyle.Justified or GridStyle.Masonry;

        if (IsFilmstrip)
        {
            _fixed = false;
            _boxes = new Rect[count];
            double pos = 0;
            if (Horizontal)
            {
                double h = Math.Max(1, height);
                for (int i = 0; i < count; i++)
                {
                    double w = geometryStyle ? h * _source!.AspectRatio(i) : ItemWidthFor(item);
                    if (!geometryStyle && Style == GridStyle.Card) w = h - LabelHeight;
                    if (!geometryStyle) w = Math.Max(w, 1);
                    _boxes[i] = new Rect(pos, 0, w, h);
                    pos += w + (geometryStyle ? Gap / 2 : 0);
                }
            }
            else
            {
                double w = Math.Max(1, width);
                for (int i = 0; i < count; i++)
                {
                    double h = geometryStyle ? w / _source!.AspectRatio(i) : (Style == GridStyle.Card ? w + LabelHeight : w);
                    _boxes[i] = new Rect(0, pos, w, h);
                    pos += h + (geometryStyle ? Gap / 2 : 0);
                }
            }
            SetExtent(pos, Horizontal ? width : height);
            return;
        }

        if (!hasGroups && !geometryStyle)
        {
            _fixed = true;
            _cellW = ItemWidthFor(item);
            _cellH = Style == GridStyle.Card ? item + 20 + LabelHeight : _cellW + Gap / 2;
            _columns = Math.Max(1, (int)Math.Floor(width / _cellW));
            if (Style == GridStyle.Tile && width > 0)
            {
                // Tiles stretch to fill the row exactly.
                _cellW = width / _columns;
                _cellH = _cellW;
                _originX = 0;
            }
            else
            {
                _originX = Math.Max(0, (width - _columns * _cellW) / 2);
            }
            int rows = (count + _columns - 1) / _columns;
            SetExtent(rows * _cellH, height);
            return;
        }

        _fixed = false;
        _boxes = new Rect[count];
        var aspects = new double[count];
        for (int i = 0; i < count; i++) aspects[i] = _source!.IsGroupRow(i) ? 1 : Math.Max(0.05, _source.AspectRatio(i));
        double y = 0;
        if (!geometryStyle)
        {
            // Grouped card/tile: uniform cells, each group starts a new line.
            double cellW = ItemWidthFor(item);
            int columns = Math.Max(1, (int)Math.Floor(width / cellW));
            if (Style == GridStyle.Tile && width > 0) cellW = width / columns;
            double cellH = Style == GridStyle.Card ? item + 20 + LabelHeight : (Style == GridStyle.Tile ? cellW : cellW + Gap / 2);
            double originX = Style == GridStyle.Tile ? 0 : Math.Max(0, (width - columns * cellW) / 2);
            int col = 0;
            for (int i = 0; i < count; i++)
            {
                if (_source!.IsGroupRow(i))
                {
                    if (col > 0) { y += cellH; col = 0; }
                    _boxes[i] = new Rect(0, y, width, GroupHeaderHeight);
                    y += GroupHeaderHeight;
                    continue;
                }
                _boxes[i] = new Rect(originX + col * cellW, y, cellW, cellH);
                if (++col >= columns) { y += cellH; col = 0; }
            }
            if (col > 0) y += cellH;
            SetExtent(y, height);
            return;
        }

        // Justified / masonry, optionally split by group headers.
        var index = new int[count];
        for (int i = 0; i < count; i++) index[i] = i;
        int runStart = -1;
        var runAspects = new List<double>();
        var runIndex = new List<int>();
        void Flush()
        {
            if (runAspects.Count == 0) return;
            var local = new int[runAspects.Count];
            for (int k = 0; k < local.Length; k++) local[k] = runIndex[k];
            y = Style == GridStyle.Masonry
                ? GridLayout.Masonry(runAspects, 0, runAspects.Count, width, item, Gap / 2, _boxes, local, y)
                : GridLayout.Justified(runAspects, 0, runAspects.Count, width, item, Gap / 2, _boxes, local, y);
            y += Gap / 2;
            runAspects.Clear();
            runIndex.Clear();
            runStart = -1;
        }
        for (int i = 0; i < count; i++)
        {
            if (_source!.IsGroupRow(i))
            {
                Flush();
                _boxes[i] = new Rect(0, y, width, GroupHeaderHeight);
                y += GroupHeaderHeight;
                continue;
            }
            if (runStart < 0) runStart = i;
            runAspects.Add(aspects[i]);
            runIndex.Add(i);
        }
        Flush();
        SetExtent(y, height);
    }

    double ItemWidthFor(double size) => Style == GridStyle.Card ? size + 20 : size;

    bool HasGroupRows()
    {
        if (_source is null) return false;
        int n = Math.Min(_source.RowCount, 1);
        for (int i = 0; i < n; i++) if (_source.IsGroupRow(i)) return true;
        return GroupedHint;
    }

    /// <summary>Set by the owner when the row list is grouped (headers may not be loaded at row 0 yet).</summary>
    public bool GroupedHint { get; set; }

    void SetExtent(double extent, double viewport)
    {
        SetAndRaise(ExtentProperty, ref _extent, extent);
        SetAndRaise(ViewportProperty, ref _viewport, viewport);
        var clamped = Math.Clamp(_offset, 0, Math.Max(0, _extent - _viewport));
        if (Math.Abs(clamped - _offset) > 0.01) SetAndRaise(OffsetProperty, ref _offset, clamped);
    }

    public Rect BoxOf(int row)
    {
        if (_fixed)
        {
            int r = row / _columns, c = row % _columns;
            return new Rect(_originX + c * _cellW, r * _cellH, _cellW, _cellH);
        }
        return row >= 0 && row < _boxes.Length ? _boxes[row] : default;
    }

    void Realize()
    {
        InvalidateArrange();
    }

    (int First, int Last) VisibleRange(Size size)
    {
        int count = _source?.RowCount ?? 0;
        if (count == 0) return (0, -1);
        double start = _offset, end = _offset + (Horizontal ? size.Width : size.Height);
        if (_fixed)
        {
            int firstRow = Math.Max(0, (int)Math.Floor(start / _cellH) - Buffer);
            int lastRow = (int)Math.Ceiling(end / _cellH) + Buffer;
            return (Math.Min(count - 1, firstRow * _columns), Math.Min(count - 1, (lastRow + 1) * _columns - 1));
        }
        double margin = (Horizontal ? size.Width : size.Height) * 0.5;
        start -= margin;
        end += margin;
        if (Style == GridStyle.Masonry && !IsFilmstrip)
        {
            int first = -1, last = -1;
            for (int i = 0; i < _boxes.Length; i++)
            {
                var b = _boxes[i];
                if (b.Bottom >= start && b.Y <= end)
                {
                    if (first < 0) first = i;
                    last = i;
                }
            }
            return first < 0 ? (0, -1) : (first, last);
        }
        // Boxes are sorted by their leading edge: binary search the first visible box.
        int lo = 0, hi = _boxes.Length - 1, firstIdx = _boxes.Length;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            double trailing = Horizontal ? _boxes[mid].Right : _boxes[mid].Bottom;
            if (trailing >= start) { firstIdx = mid; hi = mid - 1; }
            else lo = mid + 1;
        }
        int lastIdx = firstIdx;
        while (lastIdx + 1 < _boxes.Length && (Horizontal ? _boxes[lastIdx + 1].X : _boxes[lastIdx + 1].Y) <= end) lastIdx++;
        if (firstIdx >= _boxes.Length) return (0, -1);
        return (firstIdx, lastIdx);
    }

    void RealizeCore(Size size)
    {
        if (_source is null)
        {
            RecycleAll();
            return;
        }
        var (first, last) = VisibleRange(size);
        var stale = new List<int>();
        foreach (var row in _realized.Keys)
            if (row < first || row > last || row >= _source.RowCount) stale.Add(row);
        foreach (var row in stale)
        {
            var cell = _realized[row];
            _realized.Remove(row);
            Unbind(cell);
        }
        for (int row = first; row <= last; row++)
        {
            if (_realized.ContainsKey(row)) continue;
            bool group = _source.IsGroupRow(row);
            var pool = group ? _groupPool : _itemPool;
            Control cell;
            if (pool.Count > 0)
            {
                cell = pool.Pop();
                cell.IsVisible = true;
            }
            else
            {
                cell = _source.CreateCell(group);
                cell.Tag = group;
                Children.Add(cell);
            }
            _source.BindCell(cell, row);
            _realized[row] = cell;
        }
        if (first != _lastFirst || last != _lastLast)
        {
            _lastFirst = first;
            _lastLast = last;
            // Report outside the layout pass; handlers may mutate rows.
            Dispatcher.UIThread.Post(() => VisibleRangeChanged?.Invoke(first, last), DispatcherPriority.Background);
        }
    }

    void Unbind(Control cell)
    {
        _source?.UnbindCell(cell);
        cell.IsVisible = false;
        (cell.Tag is true ? _groupPool : _itemPool).Push(cell);
    }

    void RecycleAll()
    {
        foreach (var (_, cell) in _realized) Unbind(cell);
        _realized.Clear();
    }

    // ---------------------------------------------------------------------------------
    // Scrolling
    // ---------------------------------------------------------------------------------

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.Handled || (e.KeyModifiers & KeyModifiers.Control) != 0) return;
        double delta = Math.Abs(e.Delta.Y) > Math.Abs(e.Delta.X) ? e.Delta.Y : e.Delta.X;
        double step = Horizontal ? 120 : Math.Max(60, (_fixed ? _cellH : ItemSize) * 0.75);
        Offset -= delta * step;
        e.Handled = true;
    }

    /// <summary>Bring a row into view; <paramref name="center"/> centers it (filmstrip always centers).</summary>
    public void ScrollIntoView(int row, bool center = false)
    {
        if (_source is null || row < 0 || row >= _source.RowCount) return;
        if (_layoutDirty && Bounds.Size != default) ComputeLayout(Bounds.Size);
        var box = BoxOf(row);
        double start = Horizontal ? box.X : box.Y;
        double length = Horizontal ? box.Width : box.Height;
        double viewport = Horizontal ? Bounds.Width : Bounds.Height;
        if (viewport <= 0) return;
        if (center || IsFilmstrip)
        {
            Offset = start + length / 2 - viewport / 2;
            return;
        }
        if (start < _offset) Offset = start;
        else if (start + length > _offset + viewport) Offset = start + length - viewport;
    }

    /// <summary>
    /// The row reached by moving up/down one line (or one page) from <paramref name="row"/>, keeping the
    /// horizontal position. Returns -1 when geometry navigation does not apply (plain grid: use columns).
    /// </summary>
    public int NextRow(int row, bool down, bool page, Func<int, bool> isItem)
    {
        if (_source is null || row < 0) return -1;
        if (_fixed && !page) return -1;
        double viewport = Horizontal ? Bounds.Width : Bounds.Height;
        if (_fixed)
        {
            int rowsPerPage = Math.Max(1, (int)Math.Floor(viewport / _cellH));
            int step = rowsPerPage * _columns;
            return Math.Clamp(row + (down ? step : -step), 0, _source.RowCount - 1);
        }
        var current = BoxOf(row);
        double centerX = current.X + current.Width / 2;
        double target = page ? viewport : 0;
        int best = -1;
        double bestDy = double.MaxValue, bestDx = double.MaxValue;
        for (int i = 0; i < _source.RowCount; i++)
        {
            if (!isItem(i)) continue;
            var b = BoxOf(i);
            double dy = down ? b.Y - current.Y : current.Y - b.Y;
            if (dy <= 1) continue;
            double score = Math.Abs(dy - target);
            double dx = Math.Abs(b.X + b.Width / 2 - centerX);
            if (score < bestDy - 5 || (Math.Abs(score - bestDy) <= 5 && dx < bestDx))
            {
                best = i;
                bestDy = Math.Min(score, bestDy);
                bestDx = dx;
            }
        }
        return best < 0 ? row : best;
    }
}
