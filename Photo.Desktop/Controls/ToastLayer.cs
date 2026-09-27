using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Photo.Desktop.Services;

namespace Photo.Desktop.Controls;

/// <summary>Bottom-right toast stack (ToastContainer.vue). Every window shows the same shared toasts.</summary>
public sealed class ToastLayer : ItemsControl
{
    public ToastLayer()
    {
        ItemsSource = Toast.Items;
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Bottom;
        Margin = new Thickness(16, 16, 16, 40);
        ItemsPanel = new FuncTemplate<Panel?>(() => new StackPanel { Spacing = 8 });
        ItemTemplate = new FuncDataTemplate<ToastItem>((item, _) =>
        {
            var text = new TextBlock { Text = item.Message, TextWrapping = TextWrapping.Wrap, MaxWidth = 360, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            row.Children.Add(new Icon { Kind = item.Icon, Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Top });
            row.Children.Add(text);
            var border = new Border { Classes = { "toast" }, MaxWidth = 420, Padding = new Thickness(12, 8), BoxShadow = BoxShadows.Parse("0 4 16 0 #40000000"), Child = row };
            border.Bind(Border.CornerRadiusProperty, border.GetResourceObservable("RadiusBox"));
            border.Classes.Set("error", item.IsError);
            border.Classes.Set("warning", item.IsWarning);
            border.Classes.Set("success", item.IsSuccess);
            return border;
        });
    }
}
