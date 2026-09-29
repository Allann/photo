using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Photo.Desktop.ViewModels.Panels;

namespace Photo.Desktop.Views.Panels;

public partial class CollectionTrayView : UserControl
{

    public CollectionTrayView()
    {
        InitializeComponent();
        DragDrop.SetAllowDrop(List, true);
        List.AddHandler(DragDrop.DragOverEvent, OnDragOver);
        List.AddHandler(DragDrop.DropEvent, OnDrop);
        List.AddHandler(DragDrop.DragLeaveEvent, (_, _) => SetTarget(null));
    }

    Control? _target;

    void SetTarget(Control? row)
    {
        if (ReferenceEquals(row, _target)) return;
        _target?.Classes.Remove("drop-target");
        _target = row;
        _target?.Classes.Add("drop-target");
    }

    static Button? RowAt(DragEventArgs e) =>
        (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<Button>().FirstOrDefault(b => b.DataContext is SidebarNode);

    static SidebarNode? NodeAt(DragEventArgs e) =>
        (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<Control>().Select(c => c.DataContext).OfType<SidebarNode>().FirstOrDefault();

    void OnDragOver(object? sender, DragEventArgs e)
    {
        bool ok = CanDrop(e);
        e.DragEffects = ok ? DragDropEffects.Copy : DragDropEffects.None;
        SetTarget(ok ? RowAt(e) : null);
        e.Handled = true;
    }

    static bool CanDrop(DragEventArgs e) => Views.ContentDrag.Current is { Count: > 0 } && AcceptsDrop(NodeAt(e));

    /// <summary>Files can be dropped on a Member's own collection, never on the Community Collection.</summary>
    static bool AcceptsDrop(SidebarNode? node) => node is { Tag: ACollection { IsProtected: false } };

    async void OnDrop(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        SetTarget(null);
        if (DataContext is not CollectionTrayViewModel vm || NodeAt(e) is not { Tag: ACollection { IsProtected: false } collection }) return;
        var ids = Views.ContentDrag.Current;
        if (ids is not { Count: > 0 }) return;
        await vm.AddFiles(collection.Id, ids);
    }
}
