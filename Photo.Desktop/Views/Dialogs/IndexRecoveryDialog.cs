using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;

namespace Photo.Desktop.Views.Dialogs;

/// <summary>Indexing stopped on a file last time (IndexRecoveryDialog.vue). Returns true (skip), false (retry) or null (cancel).</summary>
public sealed class IndexRecoveryDialog : ModalDialog
{
    static Loc L => Loc.Instance;
    readonly CheckBox _skip = new();

    public IndexRecoveryDialog(string? filePath)
    {
        Title = L.Get("search.index.recovery.title");
        Width = 440;
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(new TextBlock { Text = L.Get("search.index.recovery.message"), TextWrapping = TextWrapping.Wrap, FontSize = 13, Classes = { "dim" } });
        stack.Children.Add(new TextBlock { Text = L.Get("search.index.recovery.file_label"), FontSize = 13, Classes = { "dim" } });
        if (!string.IsNullOrEmpty(filePath))
        {
            var reveal = new IconButton
            {
                Icon = "external", Size = IconButtonSize.Small, VerticalAlignment = VerticalAlignment.Top,
                Tooltip = L.Get(OperatingSystem.IsMacOS() ? "menu.file.reveal_in_finder" : "menu.file.reveal_in_file_explorer"),
            };
            reveal.Click += (_, _) => { try { Utils.RevealPath(filePath); } catch { } };
            var names = new StackPanel { Spacing = 4 };
            names.Children.Add(new TextBlock { Text = Fmt.FolderName(filePath), FontSize = 13, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap });
            names.Children.Add(new TextBlock { Text = filePath, FontSize = 12, TextWrapping = TextWrapping.Wrap, Classes = { "dim" } });
            var row = new DockPanel();
            DockPanel.SetDock(reveal, Dock.Right);
            row.Children.Add(reveal);
            row.Children.Add(names);
            var box = new Border { Padding = new Thickness(12, 8), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = row };
            box.Bind(Border.BorderBrushProperty, box.GetResourceObservable("BaseContent5Brush"));
            stack.Children.Add(box);
        }
        _skip.Content = L.Get("search.index.recovery.skip_once");
        _skip.Margin = new Thickness(0, 4, 0, 0);
        stack.Children.Add(_skip);

        var cancel = new Button { Content = L.Get("msgbox.cancel"), Classes = { "btn" } };
        cancel.Click += (_, _) => Cancel();
        var ok = new Button { Content = L.Get("search.index.recovery.continue"), Classes = { "btn", "primary" } };
        ok.Click += (_, _) => Close(_skip.IsChecked == true);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        stack.Children.Add(buttons);
        Body = stack;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Close(_skip.IsChecked == true);
            return;
        }
        base.OnKeyDown(e);
    }
}
