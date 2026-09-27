using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;

namespace Photo.Desktop.Views.Dialogs;

public enum MessageBoxButton { Cancel, Ok, Third }

public sealed record MessageBoxResult(MessageBoxButton Button, string Input, bool Checked)
{
    public bool IsOk => Button == MessageBoxButton.Ok;
}

public sealed class MessageBoxOptions
{
    public string Title { get; init; } = "";
    public string? Message { get; init; }
    public string? OkText { get; init; }
    /// <summary>Empty string hides the cancel button.</summary>
    public string? CancelText { get; init; }
    public string? ThirdText { get; init; }
    public bool WarningOk { get; init; }
    public bool WarningThird { get; init; }
    public string? CheckboxText { get; init; }
    public bool CheckboxChecked { get; init; }
    public bool ShowInput { get; init; }
    public string InputText { get; init; } = "";
    public string? InputPlaceholder { get; init; }
    public string? InputExtension { get; init; }
    /// <summary>Validate as a file name (no \ / : * ? " &lt; &gt; |, not empty).</summary>
    public bool ValidateFileName { get; init; }
    /// <summary>Custom validation; return an error message or null.</summary>
    public Func<string, string?>? Validator { get; init; }
    public bool MultiLine { get; init; }
    public double Width { get; init; } = 400;
    /// <summary>Runs when OK is pressed; return an error to keep the dialog open.</summary>
    public Func<MessageBoxResult, Task<string?>>? OnOk { get; init; }
}

/// <summary>Generic confirm / prompt dialog (MessageBox.vue).</summary>
public sealed class MessageBoxDialog : ModalDialog
{
    readonly MessageBoxOptions _options;
    readonly TextBox? _input;
    readonly CheckBox? _check;
    readonly TextBlock _error = new() { FontSize = 12, Margin = new Thickness(4, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
    readonly Button _ok;
    bool _busy;

    public MessageBoxDialog(MessageBoxOptions options)
    {
        _options = options;
        Title = options.Title;
        Width = options.Width;
        _error.Classes.Add("error");
        var loc = Loc.Instance;
        var stack = new StackPanel { Spacing = 8 };

        if (!string.IsNullOrEmpty(options.Message))
            stack.Children.Add(new TextBlock { Text = options.Message, TextWrapping = TextWrapping.Wrap, FontSize = 13 });

        if (!string.IsNullOrEmpty(options.CheckboxText))
        {
            _check = new CheckBox { Content = options.CheckboxText, IsChecked = options.CheckboxChecked, FontSize = 13 };
            stack.Children.Add(_check);
        }

        if (options.ShowInput)
        {
            _input = new TextBox
            {
                Text = options.InputText,
                PlaceholderText = options.InputPlaceholder,
                AcceptsReturn = options.MultiLine,
                TextWrapping = options.MultiLine ? TextWrapping.Wrap : TextWrapping.NoWrap,
                MaxLength = options.MultiLine ? 2048 : 255,
                MinHeight = options.MultiLine ? 100 : 32,
                MaxHeight = options.MultiLine ? 200 : double.PositiveInfinity,
                VerticalContentAlignment = options.MultiLine ? VerticalAlignment.Top : VerticalAlignment.Center,
            };
            _input.TextChanged += (_, _) => Validate();
            _input.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter && !options.MultiLine)
                {
                    e.Handled = true;
                    _ = Confirm();
                }
            };
            _input.AttachedToVisualTree += (_, _) =>
            {
                _input.Focus();
                _input.SelectAll();
            };
            if (!string.IsNullOrEmpty(options.InputExtension))
            {
                var row = new DockPanel();
                var ext = new TextBlock { Text = "." + options.InputExtension, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), FontSize = 13 };
                DockPanel.SetDock(ext, Dock.Right);
                row.Children.Add(ext);
                row.Children.Add(_input);
                stack.Children.Add(row);
            }
            else
            {
                stack.Children.Add(_input);
            }
        }
        stack.Children.Add(_error);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 4, 0, 0) };
        if (!string.IsNullOrEmpty(options.ThirdText))
        {
            var third = new Button { Content = options.ThirdText, Classes = { "btn", "ghost" } };
            if (options.WarningThird) third.Classes.Add("error");
            third.Click += (_, _) => Close(Result(MessageBoxButton.Third));
            buttons.Children.Add(third);
        }
        var cancelText = options.CancelText ?? loc.Get("msgbox.cancel");
        if (cancelText.Length > 0)
        {
            var cancel = new Button { Content = cancelText, Classes = { "btn" } };
            cancel.Click += (_, _) => Cancel();
            buttons.Children.Add(cancel);
        }
        _ok = new Button { Content = options.OkText ?? loc.Get("msgbox.ok"), Classes = { "btn", options.WarningOk ? "error" : "primary" } };
        _ok.Click += (_, _) => _ = Confirm();
        buttons.Children.Add(_ok);
        stack.Children.Add(buttons);
        Body = stack;
        Validate();
    }

    MessageBoxResult Result(MessageBoxButton button) => new(button, _input?.Text ?? "", _check?.IsChecked == true);

    bool Validate()
    {
        if (_input is null) return true;
        var text = _input.Text ?? "";
        string? error = null;
        if (_options.ValidateFileName)
        {
            if (text.Trim().Length == 0) error = "";
            else if (!Fmt.IsValidFileName(text)) error = Loc.Instance.Get("msgbox.file_name_invalid");
        }
        error ??= _options.Validator?.Invoke(text);
        _error.Text = error ?? "";
        bool valid = error is null;
        _ok.IsEnabled = valid && !_busy;
        return valid;
    }

    async Task Confirm()
    {
        if (_busy || !Validate()) return;
        var result = Result(MessageBoxButton.Ok);
        if (_options.OnOk is { } onOk)
        {
            _busy = true;
            _ok.IsEnabled = false;
            string? error;
            try { error = await onOk(result); }
            catch (Exception e) { error = e.Message; }
            _busy = false;
            _ok.IsEnabled = true;
            if (error is not null)
            {
                _error.Text = error;
                return;
            }
        }
        Close(result);
    }

}
