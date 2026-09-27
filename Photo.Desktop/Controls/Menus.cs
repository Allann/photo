using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Photo.Desktop.Controls;

/// <summary>A menu entry description (ContextMenu.vue menuItems): "-" labels are separators.</summary>
public sealed record MenuSpec(string Label, Action? Action = null)
{
    public string? Icon { get; init; }
    public double IconRotation { get; init; }
    public string? Shortcut { get; init; }
    public bool Disabled { get; init; }
    public bool Hidden { get; init; }
    public bool? Checked { get; init; }
    public bool Danger { get; init; }
    public IReadOnlyList<MenuSpec>? Children { get; init; }

    public static MenuSpec Separator { get; } = new("-");
    public bool IsSeparator => Label == "-";
}

public static class Menus
{
    public static List<Control> Build(IEnumerable<MenuSpec> specs)
    {
        var items = new List<Control>();
        foreach (var spec in specs)
        {
            if (spec.Hidden) continue;
            if (spec.IsSeparator)
            {
                if (items.Count > 0 && items[^1] is not Separator) items.Add(new Separator { Margin = new Thickness(4, 2) });
                continue;
            }
            var visibleChildren = spec.Children?.Where(c => !c.Hidden).ToList();
            if (spec.Children is not null && (visibleChildren is null || visibleChildren.Count == 0)) continue;
            var item = new MenuItem
            {
                Header = spec.Label,
                IsEnabled = !spec.Disabled,
                InputGesture = null,
            };
            if (spec.Icon is not null)
            {
                item.Icon = new Icon
                {
                    Kind = spec.Icon,
                    Width = 16,
                    Height = 16,
                    RenderTransformOrigin = RelativePoint.Center,
                    RenderTransform = spec.IconRotation != 0 ? new RotateTransform(spec.IconRotation) : null,
                };
            }
            else if (spec.Checked is { } isChecked)
            {
                item.Icon = new Icon { Kind = isChecked ? "ok" : null, Width = 16, Height = 16 };
            }
            if (!string.IsNullOrEmpty(spec.Shortcut))
            {
                // Show the shortcut hint as right-aligned muted text (labels are already platform specific).
                var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinWidth = 160 };
                grid.Children.Add(new TextBlock { Text = spec.Label, VerticalAlignment = VerticalAlignment.Center });
                var shortcut = new TextBlock { Text = spec.Shortcut, Opacity = 0.45, Margin = new Thickness(24, 0, 0, 0), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(shortcut, 1);
                grid.Children.Add(shortcut);
                item.Header = grid;
            }
            if (spec.Danger) item.Classes.Add("danger");
            if (visibleChildren is { Count: > 0 })
            {
                foreach (var child in Build(visibleChildren)) item.Items.Add(child);
            }
            else if (spec.Action is { } action)
            {
                item.Click += (_, _) => action();
            }
            items.Add(item);
        }
        while (items.Count > 0 && items[^1] is Separator) items.RemoveAt(items.Count - 1);
        return items;
    }

    /// <summary>Show a menu next to (or at the pointer over) a control.</summary>
    public static MenuFlyout Show(Control target, IEnumerable<MenuSpec> specs, bool atPointer = false, PlacementMode placement = PlacementMode.BottomEdgeAlignedLeft)
    {
        var flyout = new MenuFlyout { Placement = atPointer ? PlacementMode.Pointer : placement };
        foreach (var item in Build(specs)) flyout.Items.Add(item);
        flyout.ShowAt(target, atPointer);
        return flyout;
    }
}
