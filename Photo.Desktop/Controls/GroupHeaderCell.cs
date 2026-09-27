using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Photo.Desktop.Models;

namespace Photo.Desktop.Controls;

/// <summary>Group header row in the grouped grid (GridView.vue group row).</summary>
public sealed class GroupHeaderCell : Border
{
    readonly CheckBox _check = new() { MinWidth = 0, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
    readonly Icon _icon = new() { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _label = new() { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock _count = new() { FontSize = 11 };
    bool _binding;

    public GridRow? Row { get; private set; }

    /// <summary>(row, checked) — the user toggled selection of the whole group.</summary>
    public event Action<GridRow, bool>? SelectionToggled;

    public GroupHeaderCell()
    {
        Padding = new Thickness(0, 4);
        var inner = new Border
        {
            Height = 32,
            Padding = new Thickness(4, 0),
            CornerRadius = new CornerRadius(8),
        };
        inner.Bind(BackgroundProperty, inner.GetResourceObservable("Base200_30Brush"));
        _icon.Bind(Icon.ForegroundProperty, this.GetResourceObservable("BaseContent30Brush"));
        _label.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BaseContent30Brush"));
        _count.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BaseContent30Brush"));
        var badge = new Border { Classes = { "badge" }, Child = _count };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto") };
        _check.Margin = new Thickness(0, 0, 4, 0);
        Grid.SetColumn(_check, 0);
        Grid.SetColumn(_icon, 1);
        _label.Margin = new Thickness(4, 0, 0, 0);
        Grid.SetColumn(_label, 2);
        Grid.SetColumn(badge, 3);
        grid.Children.Add(_check);
        grid.Children.Add(_icon);
        grid.Children.Add(_label);
        grid.Children.Add(badge);
        inner.Child = grid;
        Child = inner;
        _check.IsCheckedChanged += (_, _) =>
        {
            if (_binding || Row is null) return;
            SelectionToggled?.Invoke(Row, _check.IsChecked == true);
        };
    }

    public void Bind(GridRow row, string icon, string label, bool selectMode, long selectedCount, bool loading)
    {
        _binding = true;
        Row = row;
        _icon.Kind = row.Icon ?? icon;
        _label.Text = label;
        _count.Text = row.CountLabel ?? Infrastructure.Fmt.Number(row.Count);
        _check.IsVisible = selectMode && !loading;
        _check.IsThreeState = true;
        _check.IsChecked = row.Count > 0 && selectedCount >= row.Count ? true : selectedCount > 0 ? null : false;
        _binding = false;
    }
}
