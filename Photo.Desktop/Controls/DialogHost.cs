using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Photo.Desktop.Controls;

/// <summary>
/// Base for in-window modal dialogs (ModalDialog.vue): a titled card over a dimmed backdrop.
/// Subclasses put their content in <see cref="Body"/> and call <see cref="Close"/>.
/// </summary>
public class ModalDialog : UserControl
{
    readonly TaskCompletionSource<object?> _completion = new();
    readonly TextBlock _title = new() { FontSize = 15, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly ContentControl _body = new();

    public ModalDialog()
    {
        var close = new IconButton { Icon = "close", Size = IconButtonSize.Small, HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => Cancel();
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 12) };
        header.Children.Add(_title);
        Grid.SetColumn(close, 1);
        header.Children.Add(close);
        var stack = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        stack.Children.Add(header);
        stack.Children.Add(_body);
        var card = new Border
        {
            Padding = new Thickness(16),
            CornerRadius = new CornerRadius(12),
            BoxShadow = BoxShadows.Parse("0 8 32 0 #60000000"),
            Child = stack,
        };
        card.Bind(Border.BackgroundProperty, card.GetResourceObservable("Base200Brush"));
        card.Bind(Border.BorderBrushProperty, card.GetResourceObservable("BaseContent10Brush"));
        card.BorderThickness = new Thickness(1);
        Content = card;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        Width = 400;
    }

    public string Title
    {
        get => _title.Text ?? "";
        set => _title.Text = value;
    }

    public object? Body
    {
        get => _body.Content;
        set => _body.Content = value;
    }

    public Task<object?> Completion => _completion.Task;

    /// <summary>Esc / close button / backdrop click behaviour.</summary>
    public virtual void Cancel() => Close(null);

    public void Close(object? result)
    {
        if (_completion.TrySetResult(result)) Closed?.Invoke(this);
    }

    public event Action<ModalDialog>? Closed;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Cancel();
        }
    }
}

/// <summary>Overlay layer that hosts the modal dialogs of one window.</summary>
public sealed class DialogHost : Panel
{
    readonly Border _backdrop = new() { Background = new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0)), IsVisible = false };

    public DialogHost()
    {
        Children.Add(_backdrop);
        IsHitTestVisible = false;
        _backdrop.PointerPressed += (_, e) => e.Handled = true;
    }

    public bool HasDialog => Children.Count > 1;

    public async Task<object?> Show(ModalDialog dialog)
    {
        Children.Add(dialog);
        _backdrop.IsVisible = true;
        IsHitTestVisible = true;
        dialog.Closed += Remove;
        dialog.AttachedToVisualTree += (_, _) =>
        {
            // Focus the first input so typing works immediately.
            var focusable = dialog.GetVisualDescendants().OfType<InputElement>()
                .FirstOrDefault(c => c is TextBox && c.Focusable && c.IsEffectivelyVisible);
            (focusable ?? dialog).Focus();
        };
        dialog.Focusable = true;
        return await dialog.Completion;
    }

    void Remove(ModalDialog dialog)
    {
        Children.Remove(dialog);
        bool any = Children.Count > 1;
        _backdrop.IsVisible = any;
        IsHitTestVisible = any;
        if (any) (Children[^1] as Control)?.Focus();
    }

    public ModalDialog? Top => Children.Count > 1 ? Children[^1] as ModalDialog : null;
}
