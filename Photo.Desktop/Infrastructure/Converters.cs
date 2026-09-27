using Avalonia;
using Avalonia.Data.Converters;

namespace Photo.Desktop.Infrastructure;

/// <summary>Small value converters used by the XAML views.</summary>
public static class Conv
{
    /// <summary>true → 0.5 opacity (dimmed rows, inaccessible albums).</summary>
    public static readonly IValueConverter DimIfTrue = new FuncValueConverter<bool, double>(b => b ? 0.5 : 1);

    /// <summary>false → 0.5 opacity.</summary>
    public static readonly IValueConverter DimIfFalse = new FuncValueConverter<bool, double>(b => b ? 1 : 0.5);

    /// <summary>A double indent → left margin.</summary>
    public static readonly IValueConverter LeftMargin = new FuncValueConverter<double, Thickness>(d => new Thickness(d, 0, 0, 0));

    /// <summary>true → 90° (expanded chevrons).</summary>
    public static readonly IValueConverter ExpandedAngle = new FuncValueConverter<bool, double>(b => b ? 90 : 0);

    /// <summary>Filled / empty star icon for rating slots.</summary>
    public static readonly IValueConverter StarKind = new FuncValueConverter<bool, string>(b => b ? "star-filled" : "star");

    /// <summary>Collection tray chevron: up when collapsed, down when expanded.</summary>
    public static readonly IValueConverter TrayChevron = new FuncValueConverter<bool, double>(b => b ? 180 : 0);

    public static readonly IValueConverter HeartKind = new FuncValueConverter<bool, string>(b => b ? "heart-fill" : "heart");

    /// <summary>Translate a locale key.</summary>
    public static readonly IValueConverter Translate = new FuncValueConverter<string?, string>(key => key is null ? "" : Loc.Instance.Get(key));
}
