using Avalonia;
using Avalonia.Controls;

namespace Photo.Desktop.Controls;

public enum IconButtonSize { Small, Medium, Large }

/// <summary>
/// Ghost square button with an icon (the original TButton): muted until hovered, primary-colored
/// icon when selected, optional tooltip with a shortcut hint.
/// </summary>
public class IconButton : Button
{
    public static readonly StyledProperty<string?> IconProperty =
        AvaloniaProperty.Register<IconButton, string?>(nameof(Icon));

    public static readonly StyledProperty<IconButtonSize> SizeProperty =
        AvaloniaProperty.Register<IconButton, IconButtonSize>(nameof(Size), IconButtonSize.Medium);

    public static readonly StyledProperty<bool> IsSelectedProperty =
        AvaloniaProperty.Register<IconButton, bool>(nameof(IsSelected));

    public static readonly StyledProperty<string?> TooltipProperty =
        AvaloniaProperty.Register<IconButton, string?>(nameof(Tooltip));

    public static readonly StyledProperty<string?> ShortcutProperty =
        AvaloniaProperty.Register<IconButton, string?>(nameof(Shortcut));

    public static readonly StyledProperty<double> IconRotationProperty =
        AvaloniaProperty.Register<IconButton, double>(nameof(IconRotation));

    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<IconButton, string?>(nameof(Label));

    public static readonly DirectProperty<IconButton, double> IconSizeProperty =
        AvaloniaProperty.RegisterDirect<IconButton, double>(nameof(IconSize), o => o.IconSize);

    public static readonly DirectProperty<IconButton, double> ButtonSideProperty =
        AvaloniaProperty.RegisterDirect<IconButton, double>(nameof(ButtonSide), o => o.ButtonSide);

    public string? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public IconButtonSize Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public bool IsSelected { get => GetValue(IsSelectedProperty); set => SetValue(IsSelectedProperty, value); }
    public string? Tooltip { get => GetValue(TooltipProperty); set => SetValue(TooltipProperty, value); }
    public string? Shortcut { get => GetValue(ShortcutProperty); set => SetValue(ShortcutProperty, value); }
    public double IconRotation { get => GetValue(IconRotationProperty); set => SetValue(IconRotationProperty, value); }
    public string? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    public double IconSize => Size switch { IconButtonSize.Small => 16, IconButtonSize.Large => 24, _ => 20 };
    public double ButtonSide => Size switch { IconButtonSize.Small => 24, IconButtonSize.Large => 48, _ => 32 };

    protected override Type StyleKeyOverride => typeof(IconButton);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SizeProperty)
        {
            RaisePropertyChanged(IconSizeProperty, 0d, IconSize);
            RaisePropertyChanged(ButtonSideProperty, 0d, ButtonSide);
        }
        else if (change.Property == IsSelectedProperty)
        {
            PseudoClasses.Set(":selected", IsSelected);
        }
        if (change.Property == TooltipProperty || change.Property == ShortcutProperty)
        {
            var tip = Tooltip;
            if (!string.IsNullOrEmpty(tip) && !string.IsNullOrEmpty(Shortcut)) tip = $"{tip}  ({Shortcut})";
            ToolTip.SetTip(this, string.IsNullOrEmpty(tip) ? null : tip);
        }
    }
}
