using Avalonia.Controls;
using Photo.Desktop.ViewModels.Panels;

namespace Photo.Desktop.Views.Panels;

public partial class PersonPanelView : UserControl
{
    public PersonPanelView()
    {
        InitializeComponent();
        // Load the next page when the list is scrolled near its end.
        Scroller.ScrollChanged += (_, _) =>
        {
            if (DataContext is not PersonPanelViewModel { HasMore: true, IsLoading: false } vm) return;
            if (Scroller.Offset.Y + Scroller.Viewport.Height >= Scroller.Extent.Height - 200) vm.LoadMore();
        };
    }
}
