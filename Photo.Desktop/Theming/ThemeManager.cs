using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace Photo.Desktop.Theming;

/// <summary>
/// Publishes the active daisyUI palette as application resources. XAML references them with
/// DynamicResource so a theme switch restyles every open window in place.
/// </summary>
public static class ThemeManager
{
    /// <summary>Tailwind-style opacity variants used across the original UI (e.g. text-base-content/70).</summary>
    static readonly (string Token, string Name, double Opacity)[] Variants =
    [
        ("base-content", "BaseContent70", 0.70),
        ("base-content", "BaseContent60", 0.60),
        ("base-content", "BaseContent50", 0.50),
        ("base-content", "BaseContent40", 0.40),
        ("base-content", "BaseContent30", 0.30),
        ("base-content", "BaseContent20", 0.20),
        ("base-content", "BaseContent15", 0.15),
        ("base-content", "BaseContent10", 0.10),
        ("base-content", "BaseContent5", 0.05),
        ("base-100", "Base100_30", 0.30),
        ("base-100", "Base100_50", 0.50),
        ("base-100", "Base100_70", 0.70),
        ("base-200", "Base200_30", 0.30),
        ("base-200", "Base200_70", 0.70),
        ("base-200", "Base200_95", 0.95),
        ("base-300", "Base300_30", 0.30),
        ("base-300", "Base300_50", 0.50),
        ("base-300", "Base300_60", 0.60),
        ("base-300", "Base300_80", 0.80),
        ("primary", "Primary50", 0.50),
        ("primary", "Primary20", 0.20),
        ("error", "Error70", 0.70),
        ("error", "Error20", 0.20),
        ("warning", "Warning20", 0.20),
    ];

    static readonly string[] Tokens =
    [
        "base-100", "base-200", "base-300", "base-content", "primary", "primary-content", "secondary", "secondary-content",
        "accent", "accent-content", "neutral", "neutral-content", "info", "info-content", "success", "success-content",
        "warning", "warning-content", "error", "error-content",
    ];

    public static ThemePalette Current { get; private set; } = ThemeCatalog.Get("dark");

    public static event Action? ThemeChanged;

    public static void Apply(int appearance, int lightTheme, int darkTheme)
    {
        var palette = ThemeCatalog.Resolve(appearance, appearance == 0 ? lightTheme : darkTheme);
        Apply(palette);
    }

    public static void Apply(ThemePalette palette)
    {
        Current = palette;
        var app = Application.Current;
        if (app is null) return;
        var res = app.Resources;

        foreach (var token in Tokens)
        {
            var name = ResourceName(token);
            var color = palette[token];
            res[name + "Color"] = color;
            res[name + "Brush"] = new SolidColorBrush(color);
        }
        foreach (var (token, name, opacity) in Variants)
            res[name + "Brush"] = new SolidColorBrush(palette[token], opacity);

        res["RadiusBox"] = new CornerRadius(palette.RadiusBox);
        res["RadiusField"] = new CornerRadius(palette.RadiusField);
        res["RadiusSelector"] = new CornerRadius(palette.RadiusSelector);
        res["RadiusBoxValue"] = palette.RadiusBox;

        // Keep Fluent's own chrome (menus, scrollbars, pickers) in the palette's family.
        res["SystemAccentColor"] = palette["primary"];
        res["SystemAccentColorLight1"] = palette["primary"];
        res["SystemAccentColorLight2"] = palette["primary"];
        res["SystemAccentColorLight3"] = palette["primary"];
        res["SystemAccentColorDark1"] = palette["primary"];
        res["SystemAccentColorDark2"] = palette["primary"];
        res["SystemAccentColorDark3"] = palette["primary"];
        app.RequestedThemeVariant = palette.IsDark ? ThemeVariant.Dark : ThemeVariant.Light;

        ThemeChanged?.Invoke();
    }

    /// <summary>"base-content" → "BaseContent", "base-100" → "Base100".</summary>
    static string ResourceName(string token) =>
        string.Concat(token.Split('-').Select(p => char.ToUpperInvariant(p[0]) + p[1..]));
}
