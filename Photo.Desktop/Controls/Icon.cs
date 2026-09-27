using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Photo.Desktop.Controls;

/// <summary>Draws a named icon from Assets/Icons in the inherited foreground color.</summary>
public sealed class Icon : Control
{
    public static readonly StyledProperty<string?> KindProperty =
        AvaloniaProperty.Register<Icon, string?>(nameof(Kind));

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<Icon>();

    /// <summary>Scales the stroke width relative to the SVG's own (1 = as authored).</summary>
    public static readonly StyledProperty<double> StrokeScaleProperty =
        AvaloniaProperty.Register<Icon, double>(nameof(StrokeScale), 1.0);

    static Icon()
    {
        AffectsRender<Icon>(KindProperty, ForegroundProperty, StrokeScaleProperty);
        AffectsMeasure<Icon>(KindProperty);
    }

    public Icon()
    {
        Width = 20;
        Height = 20;
    }

    public string? Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public double StrokeScale
    {
        get => GetValue(StrokeScaleProperty);
        set => SetValue(StrokeScaleProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var data = IconData.Get(Kind);
        var brush = Foreground;
        if (data is null || brush is null || Bounds.Width <= 0 || Bounds.Height <= 0) return;

        double scale = Math.Min(Bounds.Width / data.ViewBoxWidth, Bounds.Height / data.ViewBoxHeight);
        double dx = (Bounds.Width - data.ViewBoxWidth * scale) / 2;
        double dy = (Bounds.Height - data.ViewBoxHeight * scale) / 2;
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(dx, dy)))
        {
            foreach (var part in data.Parts)
            {
                var pen = part.Stroke
                    ? new Pen(brush, part.StrokeWidth * StrokeScale, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round)
                    : null;
                context.DrawGeometry(part.Fill ? brush : null, pen, part.Geometry);
            }
        }
    }
}
