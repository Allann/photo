using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Avalonia.Media;
using Avalonia.Platform;

namespace Photo.Desktop.Controls;

/// <summary>One drawable part of an icon: a geometry that is filled and/or stroked with the icon color.</summary>
public sealed record IconPart(Geometry Geometry, bool Fill, bool Stroke, double StrokeWidth);

/// <summary>
/// Parsed icon from Assets/Icons/*.svg (the same Tabler-style set the original UI shipped).
/// Only the constructs those files use are supported: path, circle, rect, line, polyline and
/// inherited fill/stroke attributes. "currentColor" maps to the control's foreground.
/// </summary>
public sealed class IconData
{
    public required string Name { get; init; }
    public required double ViewBoxWidth { get; init; }
    public required double ViewBoxHeight { get; init; }
    public required IReadOnlyList<IconPart> Parts { get; init; }

    static readonly Dictionary<string, IconData?> Cache = new(StringComparer.Ordinal);

    public static IconData? Get(string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        lock (Cache)
        {
            if (Cache.TryGetValue(name, out var cached)) return cached;
            IconData? data = null;
            try
            {
                var uri = new Uri($"avares://Photo.Desktop/Assets/Icons/{name}.svg");
                if (AssetLoader.Exists(uri))
                {
                    using var stream = AssetLoader.Open(uri);
                    data = Parse(name, XDocument.Load(stream));
                }
            }
            catch (Exception e)
            {
                Photo.Library.Core.Log.Error($"Failed to load icon {name}: {e.Message}");
            }
            Cache[name] = data;
            return data;
        }
    }

    sealed record Paint(string? Fill, string? Stroke, double StrokeWidth);

    static IconData Parse(string name, XDocument doc)
    {
        var root = doc.Root!;
        double vbW = 24, vbH = 24;
        if ((string?)root.Attribute("viewBox") is { } vb)
        {
            var nums = vb.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)
                .Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            if (nums.Length == 4) { vbW = nums[2]; vbH = nums[3]; }
        }
        var parts = new List<IconPart>();
        Walk(root, new Paint("black", null, 1), parts);
        return new IconData { Name = name, ViewBoxWidth = vbW, ViewBoxHeight = vbH, Parts = parts };
    }

    static Paint Inherit(XElement e, Paint parent)
    {
        double width = parent.StrokeWidth;
        if ((string?)e.Attribute("stroke-width") is { } sw
            && double.TryParse(sw, NumberStyles.Float, CultureInfo.InvariantCulture, out var w)) width = w;
        return new Paint((string?)e.Attribute("fill") ?? parent.Fill, (string?)e.Attribute("stroke") ?? parent.Stroke, width);
    }

    static void Walk(XElement element, Paint inherited, List<IconPart> parts)
    {
        var paint = Inherit(element, inherited);
        foreach (var child in element.Elements())
        {
            var local = child.Name.LocalName;
            if (local is "defs" or "title") continue;
            if (local == "g")
            {
                Walk(child, paint, parts);
                continue;
            }
            var childPaint = Inherit(child, paint);
            var data = local switch
            {
                "path" => (string?)child.Attribute("d"),
                "circle" => Circle(child),
                "rect" => Rect(child),
                "line" => $"M{A(child, "x1")} {A(child, "y1")} L{A(child, "x2")} {A(child, "y2")}",
                "polyline" => Poly(child, false),
                "polygon" => Poly(child, true),
                _ => null,
            };
            if (string.IsNullOrWhiteSpace(data)) continue;
            // Tabler's invisible bounding-box path: stroke="none" fill="none".
            bool fill = IsPainted(childPaint.Fill);
            bool stroke = IsPainted(childPaint.Stroke);
            if (!fill && !stroke) continue;
            Geometry geometry;
            try { geometry = Geometry.Parse(data); }
            catch { continue; }
            parts.Add(new IconPart(geometry, fill, stroke, childPaint.StrokeWidth));
        }
    }

    static bool IsPainted(string? paint) => paint is not null && paint != "none";

    static string A(XElement e, string name) => (string?)e.Attribute(name) ?? "0";

    static double D(XElement e, string name) =>
        double.TryParse((string?)e.Attribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    static string F(double v) => v.ToString(CultureInfo.InvariantCulture);

    static string Circle(XElement e)
    {
        double cx = D(e, "cx"), cy = D(e, "cy"), r = D(e, "r");
        return $"M{F(cx - r)} {F(cy)} A{F(r)} {F(r)} 0 1 0 {F(cx + r)} {F(cy)} A{F(r)} {F(r)} 0 1 0 {F(cx - r)} {F(cy)} Z";
    }

    static string Rect(XElement e)
    {
        double x = D(e, "x"), y = D(e, "y"), w = D(e, "width"), h = D(e, "height");
        double rx = Math.Min(D(e, "rx"), Math.Min(w, h) / 2);
        if (rx <= 0) return $"M{F(x)} {F(y)} H{F(x + w)} V{F(y + h)} H{F(x)} Z";
        var sb = new StringBuilder();
        sb.Append($"M{F(x + rx)} {F(y)} H{F(x + w - rx)} A{F(rx)} {F(rx)} 0 0 1 {F(x + w)} {F(y + rx)} ");
        sb.Append($"V{F(y + h - rx)} A{F(rx)} {F(rx)} 0 0 1 {F(x + w - rx)} {F(y + h)} ");
        sb.Append($"H{F(x + rx)} A{F(rx)} {F(rx)} 0 0 1 {F(x)} {F(y + h - rx)} ");
        sb.Append($"V{F(y + rx)} A{F(rx)} {F(rx)} 0 0 1 {F(x + rx)} {F(y)} Z");
        return sb.ToString();
    }

    static string Poly(XElement e, bool close)
    {
        var nums = ((string?)e.Attribute("points") ?? "")
            .Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
        if (nums.Length < 4) return "";
        var sb = new StringBuilder($"M{nums[0]} {nums[1]}");
        for (int i = 2; i + 1 < nums.Length; i += 2) sb.Append($" L{nums[i]} {nums[i + 1]}");
        if (close) sb.Append(" Z");
        return sb.ToString();
    }
}
