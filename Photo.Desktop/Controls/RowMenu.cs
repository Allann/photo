using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Photo.Desktop.Controls;

/// <summary>A row view model that can supply a context menu.</summary>
public interface IMenuProvider
{
    Task<IReadOnlyList<MenuSpec>> GetMenu();
}

/// <summary>
/// Attached behaviour for list rows: <c>RowMenu.Context="True"</c> opens the DataContext's menu on right click,
/// <c>RowMenu.OnClick="True"</c> (on a "more" button) opens it below the button.
/// </summary>
public static class RowMenu
{
    public static readonly AttachedProperty<bool> ContextProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Context", typeof(RowMenu));

    public static readonly AttachedProperty<bool> OnClickProperty =
        AvaloniaProperty.RegisterAttached<Button, bool>("OnClick", typeof(RowMenu));

    /// <summary>A fixed menu (IEnumerable&lt;MenuSpec&gt;) opened when the button is clicked.</summary>
    public static readonly AttachedProperty<IEnumerable<MenuSpec>?> ItemsProperty =
        AvaloniaProperty.RegisterAttached<Button, IEnumerable<MenuSpec>?>("Items", typeof(RowMenu));

    public static IEnumerable<MenuSpec>? GetItems(Button c) => c.GetValue(ItemsProperty);
    public static void SetItems(Button c, IEnumerable<MenuSpec>? value) => c.SetValue(ItemsProperty, value);

    static RowMenu()
    {
        ItemsProperty.Changed.AddClassHandler<Button>((button, e) =>
        {
            button.Click -= OnItemsButtonClick;
            if (e.NewValue is not null) button.Click += OnItemsButtonClick;
        });
        ContextProperty.Changed.AddClassHandler<Control>((control, e) =>
        {
            control.ContextRequested -= OnContextRequested;
            if (e.NewValue is true) control.ContextRequested += OnContextRequested;
        });
        OnClickProperty.Changed.AddClassHandler<Button>((button, e) =>
        {
            button.Click -= OnButtonClick;
            if (e.NewValue is true) button.Click += OnButtonClick;
        });
    }

    public static bool GetContext(Control c) => c.GetValue(ContextProperty);
    public static void SetContext(Control c, bool value) => c.SetValue(ContextProperty, value);
    public static bool GetOnClick(Button c) => c.GetValue(OnClickProperty);
    public static void SetOnClick(Button c, bool value) => c.SetValue(OnClickProperty, value);

    static async void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not Control { DataContext: IMenuProvider provider } control) return;
        e.Handled = true;
        var specs = await provider.GetMenu();
        if (specs.Count > 0) Menus.Show(control, specs, atPointer: true);
    }

    static void OnItemsButtonClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || GetItems(button) is not { } items) return;
        e.Handled = true;
        Menus.Show(button, items.ToList());
    }

    static async void OnButtonClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: IMenuProvider provider } button) return;
        e.Handled = true;
        var specs = await provider.GetMenu();
        if (specs.Count > 0) Menus.Show(button, specs);
    }
}
