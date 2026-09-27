using System.Globalization;
using Avalonia.Media;

namespace Photo.Desktop.Theming;

/// <summary>A resolved daisyUI theme.</summary>
public sealed record ThemePalette(
    string Name,
    bool IsDark,
    IReadOnlyDictionary<string, Color> Colors,
    double RadiusBox,
    double RadiusField,
    double RadiusSelector)
{
    public Color this[string token] => Colors.TryGetValue(token, out var c) ? c : global::Avalonia.Media.Colors.Magenta;
}

/// <summary>The daisyUI themes the original app offered, split by appearance like setTheme() in utils.ts.</summary>
public static partial class ThemeCatalog
{
    public static readonly string[] LightThemes =
    [
        "light", "cupcake", "bumblebee", "emerald", "corporate", "retro", "cyberpunk", "valentine", "garden", "lofi",
        "pastel", "fantasy", "wireframe", "cmyk", "autumn", "acid", "lemonade", "winter", "nord", "caramellatte", "silk",
    ];

    public static readonly string[] DarkThemes =
    [
        "dark", "synthwave", "halloween", "forest", "aqua", "black", "luxury", "dracula", "business", "night", "coffee",
        "dim", "sunset", "abyss",
    ];

    static readonly Dictionary<string, ThemePalette> Cache = new();

    /// <summary>appearance 0 = light, 1 = dark; out-of-range ids fall back to the first theme.</summary>
    public static ThemePalette Resolve(int appearance, int themeId)
    {
        var list = appearance == 0 ? LightThemes : DarkThemes;
        var name = themeId >= 0 && themeId < list.Length ? list[themeId] : list[0];
        return Get(name);
    }

    public static ThemePalette Get(string name)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(name, out var cached)) return cached;
            if (!Raw.TryGetValue(name, out var raw)) raw = Raw["dark"];
            var colors = new Dictionary<string, Color>();
            foreach (var (key, value) in raw)
            {
                if (!key.StartsWith("color-", StringComparison.Ordinal) || key == "color-scheme") continue;
                colors[key["color-".Length..]] = ParseOklch(value);
            }
            var palette = new ThemePalette(
                name,
                raw.TryGetValue("color-scheme", out var scheme) && scheme == "dark",
                colors,
                ParseRem(raw.GetValueOrDefault("radius-box"), 0.5),
                ParseRem(raw.GetValueOrDefault("radius-field"), 0.25),
                ParseRem(raw.GetValueOrDefault("radius-selector"), 0.5));
            Cache[name] = palette;
            return palette;
        }
    }

    static double ParseRem(string? value, double fallbackRem)
    {
        if (value is null) return fallbackRem * 16;
        var v = value.Trim();
        if (v.EndsWith("rem", StringComparison.Ordinal)
            && double.TryParse(v[..^3], NumberStyles.Float, CultureInfo.InvariantCulture, out var rem)) return rem * 16;
        if (v.EndsWith("px", StringComparison.Ordinal)
            && double.TryParse(v[..^2], NumberStyles.Float, CultureInfo.InvariantCulture, out var px)) return px;
        return fallbackRem * 16;
    }

    /// <summary>Convert a CSS <c>oklch(L C H)</c> value to an sRGB color.</summary>
    public static Color ParseOklch(string css)
    {
        var inner = css.Trim();
        int open = inner.IndexOf('('), close = inner.LastIndexOf(')');
        if (open < 0 || close <= open) return Colors.Magenta;
        var parts = inner[(open + 1)..close].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3) return Colors.Magenta;
        double l = parts[0].EndsWith('%')
            ? double.Parse(parts[0][..^1], CultureInfo.InvariantCulture) / 100
            : double.Parse(parts[0], CultureInfo.InvariantCulture);
        double c = double.Parse(parts[1], CultureInfo.InvariantCulture);
        double h = double.Parse(parts[2], CultureInfo.InvariantCulture) * Math.PI / 180;
        double a = c * Math.Cos(h), b = c * Math.Sin(h);

        double l_ = l + 0.3963377774 * a + 0.2158037573 * b;
        double m_ = l - 0.1055613458 * a - 0.0638541728 * b;
        double s_ = l - 0.0894841775 * a - 1.2914855480 * b;
        double ll = l_ * l_ * l_, mm = m_ * m_ * m_, ss = s_ * s_ * s_;

        double r = 4.0767416621 * ll - 3.3077115913 * mm + 0.2309699292 * ss;
        double g = -1.2684380046 * ll + 2.6097574011 * mm - 0.3413193965 * ss;
        double bl = -0.0041960863 * ll - 0.7034186147 * mm + 1.7076147010 * ss;
        return Color.FromRgb(Gamma(r), Gamma(g), Gamma(bl));
    }

    static byte Gamma(double linear)
    {
        double v = linear <= 0.0031308 ? 12.92 * linear : 1.055 * Math.Pow(linear, 1 / 2.4) - 0.055;
        return (byte)Math.Clamp(Math.Round(v * 255), 0, 255);
    }
}
