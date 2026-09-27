using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.Controls;

/// <summary>Luma + RGB histogram of a bitmap (ImageHistogram.vue). Channel visibility is kept in the info-panel settings.</summary>
public sealed class HistogramView : StackPanel
{
    const int L = 1, R = 2, G = 4, B = 8;
    readonly double[][] _bins = [new double[256], new double[256], new double[256], new double[256]];
    readonly HistogramCanvas _canvas;
    readonly StackPanel _legend = new() { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center };

    public HistogramView(Bitmap bitmap)
    {
        Spacing = 6;
        Compute(bitmap);
        _canvas = new HistogramCanvas(this) { Height = 72 };
        Children.Add(_canvas);
        Children.Add(_legend);
        RenderLegend();
    }

    static int Mask
    {
        get => UiSettings.Instance.InfoPanel.HistogramChannels is var m and > 0 ? m : 15;
        set => UiSettings.Instance.InfoPanel.HistogramChannels = value;
    }

    void Compute(Bitmap bitmap)
    {
        var size = bitmap.PixelSize;
        if (size.Width <= 0 || size.Height <= 0) return;
        int stride = size.Width * 4;
        var buffer = new byte[stride * size.Height];
        var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try { bitmap.CopyPixels(new PixelRect(size), handle.AddrOfPinnedObject(), buffer.Length, stride); }
        catch { return; }
        finally { handle.Free(); }
        bool rgba = bitmap.Format == PixelFormats.Rgba8888;
        for (int i = 0; i < buffer.Length; i += 4)
        {
            int r = rgba ? buffer[i] : buffer[i + 2], g = buffer[i + 1], b = rgba ? buffer[i + 2] : buffer[i];
            int luma = (int)Math.Round(0.2126 * r + 0.7152 * g + 0.0722 * b);
            _bins[0][Math.Clamp(luma, 0, 255)]++;
            _bins[1][r]++;
            _bins[2][g]++;
            _bins[3][b]++;
        }
        // Normalize with a sqrt curve so dark/bright spikes do not flatten the rest.
        foreach (var channel in _bins)
        {
            double max = 0;
            for (int i = 0; i < 256; i++) max = Math.Max(max, Math.Sqrt(channel[i]));
            for (int i = 0; i < 256; i++) channel[i] = max > 0 ? Math.Sqrt(channel[i]) / max : 0;
        }
    }

    void RenderLegend()
    {
        _legend.Children.Clear();
        foreach (var (bit, label, color) in new[] { (L, "L", Color.FromRgb(148, 163, 184)), (R, "R", Color.FromRgb(239, 68, 68)), (G, "G", Color.FromRgb(34, 197, 94)), (B, "B", Color.FromRgb(59, 130, 246)) })
        {
            bool on = (Mask & bit) != 0;
            var t = new TextBlock { Text = label, FontSize = 11, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(color), Opacity = on ? 1 : 0.3, Cursor = new Cursor(StandardCursorType.Hand) };
            int b = bit;
            t.PointerPressed += (_, _) =>
            {
                int next = Mask ^ b;
                Mask = next == 0 ? 15 : next;
                RenderLegend();
                _canvas.InvalidateVisual();
            };
            _legend.Children.Add(t);
        }
    }

    sealed class HistogramCanvas(HistogramView owner) : Control
    {
        public override void Render(DrawingContext ctx)
        {
            var w = Bounds.Width;
            var h = Bounds.Height;
            if (w <= 0 || h <= 0) return;
            var grid = new Pen(new SolidColorBrush(Color.FromArgb(40, 128, 128, 128)), 0.5);
            for (int i = 1; i < 4; i++) ctx.DrawLine(grid, new Point(w * i / 4, 0), new Point(w * i / 4, h));
            int mask = Mask;
            var fills = new IBrush[]
            {
                new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                    GradientStops = { new GradientStop(Color.FromArgb(158, 148, 163, 184), 0), new GradientStop(Color.FromArgb(31, 148, 163, 184), 1) },
                },
                new SolidColorBrush(Color.FromArgb(90, 239, 68, 68)),
                new SolidColorBrush(Color.FromArgb(90, 34, 197, 94)),
                new SolidColorBrush(Color.FromArgb(90, 59, 130, 246)),
            };
            for (int c = 0; c < 4; c++)
            {
                if ((mask & (1 << c)) == 0) continue;
                var geometry = new StreamGeometry();
                using (var g = geometry.Open())
                {
                    g.BeginFigure(new Point(0, h), true);
                    for (int i = 0; i < 256; i++) g.LineTo(new Point(w * i / 255, h - owner._bins[c][i] * h));
                    g.LineTo(new Point(w, h));
                    g.EndFigure(true);
                }
                ctx.DrawGeometry(fills[c], null, geometry);
            }
        }
    }
}
