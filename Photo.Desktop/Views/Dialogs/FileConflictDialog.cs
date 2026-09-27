using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;

namespace Photo.Desktop.Views.Dialogs;

public sealed record FileConflictResult(string Policy, bool ApplyAll);

/// <summary>"File already exists" prompt: skip / keep both / replace (FileConflictDialog.vue).</summary>
public sealed class FileConflictDialog : ModalDialog
{
    readonly CheckBox _applyAll;

    public FileConflictDialog(string name, string destination, bool showApplyAll, bool allowReplace)
    {
        var loc = Loc.Instance;
        Title = loc.Get("msgbox.file_conflict.title");
        Width = 440;
        var stack = new StackPanel { Spacing = 12 };
        stack.Children.Add(new TextBlock
        {
            Text = loc.T("msgbox.file_conflict.message", ("name", name), ("destination", destination)),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13,
        });
        _applyAll = new CheckBox { Content = loc.Get("msgbox.file_conflict.apply_all"), IsVisible = showApplyAll, FontSize = 13 };
        stack.Children.Add(_applyAll);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        Button Make(string key, string policy, params string[] classes)
        {
            var b = new Button { Content = loc.Get(key), Classes = { "btn" } };
            foreach (var c in classes) b.Classes.Add(c);
            b.Click += (_, _) => Close(new FileConflictResult(policy, _applyAll.IsChecked == true));
            return b;
        }
        buttons.Children.Add(Make("msgbox.file_conflict.skip", "skip", "ghost"));
        buttons.Children.Add(Make("msgbox.file_conflict.keep_both", "keep_both"));
        if (allowReplace) buttons.Children.Add(Make("msgbox.file_conflict.replace", "replace", "error"));
        stack.Children.Add(buttons);
        Body = stack;
    }

    public override void Cancel() => Close(new FileConflictResult("skip", false));
}
