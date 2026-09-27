using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace Photo.Desktop.Controls;

/// <summary>Filter input with a search icon and a clear button (sidebar search inputs). Esc clears.</summary>
public sealed class SearchBox : TextBox
{
    protected override Type StyleKeyOverride => typeof(TextBox);

    readonly IconButton _clear = new() { Icon = "close", Size = IconButtonSize.Small, IsVisible = false, Margin = new Thickness(0, 0, 2, 0) };

    public SearchBox()
    {
        InnerLeftContent = new Icon { Kind = "search", Width = 16, Height = 16, Margin = new Thickness(8, 0, 0, 0), Opacity = 0.4, VerticalAlignment = VerticalAlignment.Center };
        InnerRightContent = _clear;
        _clear.Click += (_, _) =>
        {
            Text = "";
            Focus();
        };
        MinHeight = 32;
        FontSize = 13;
        TextChanged += (_, _) => _clear.IsVisible = !string.IsNullOrEmpty(Text);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !string.IsNullOrEmpty(Text))
        {
            Text = "";
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }
}
