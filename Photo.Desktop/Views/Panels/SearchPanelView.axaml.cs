using Avalonia.Controls;
using Avalonia.Threading;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.ViewModels.Panels;

namespace Photo.Desktop.Views.Panels;

public partial class SearchPanelView : UserControl
{
    SearchPanelViewModel? _vm;
    IDisposable? _focusSub;

    public SearchPanelView()
    {
        InitializeComponent();
        AttachedToVisualTree += (_, _) =>
        {
            _focusSub = AppEvents.On("focus-search-input", _ => FocusInput());
            FocusInput();
        };
        DetachedFromVisualTree += (_, _) => _focusSub?.Dispose();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) _vm.FocusRequested -= FocusInput;
        _vm = DataContext as SearchPanelViewModel;
        if (_vm is not null) _vm.FocusRequested += FocusInput;
    }

    void FocusInput() => Dispatcher.UIThread.Post(() =>
    {
        QueryBox.Focus();
        QueryBox.SelectAll();
    }, DispatcherPriority.Background);
}
