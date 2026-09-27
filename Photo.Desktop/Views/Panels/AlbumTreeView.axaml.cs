using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Photo.Desktop.ViewModels.Panels;

namespace Photo.Desktop.Views.Panels;

public partial class AlbumTreeView : UserControl
{
    AlbumTreeViewModel? _tree;

    public AlbumTreeView()
    {
        InitializeComponent();
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => SetDropTarget(null));
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    /// <summary>Handles gallery items dropped on a folder (set by the shell; main tree only).</summary>
    public static Func<IReadOnlyList<FileId>, AlbumId, string, bool, Task>? DropHandler { get; set; }

    Control? _dropTarget;

    (AlbumId AlbumId, string Path, Control Row)? TargetAt(DragEventArgs e)
    {
        foreach (var visual in (e.Source as Visual)?.GetSelfAndVisualAncestors() ?? [])
        {
            if (visual is not Button row) continue;
            if (row.DataContext is FolderNode folder && folder.Album.IsAccessible) return (folder.Album.Id, folder.Path, row);
            if (row.DataContext is AlbumNode album && album.IsAccessible) return (album.Id, album.Album.Path, row);
        }
        return null;
    }

    void SetDropTarget(Control? row)
    {
        if (ReferenceEquals(row, _dropTarget)) return;
        _dropTarget?.Classes.Remove("drop-target");
        _dropTarget = row;
        _dropTarget?.Classes.Add("drop-target");
    }

    void OnDragOver(object? sender, DragEventArgs e)
    {
        var target = _tree?.IsMainMode == true && Views.ContentDrag.Current is { Count: > 0 } ? TargetAt(e) : null;
        e.DragEffects = target is null ? DragDropEffects.None : (e.KeyModifiers & KeyModifiers.Control) != 0 ? DragDropEffects.Copy : DragDropEffects.Move;
        SetDropTarget(target?.Row);
        e.Handled = true;
    }

    async void OnDrop(object? sender, DragEventArgs e)
    {
        SetDropTarget(null);
        if (Views.ContentDrag.Current is not { Count: > 0 } ids || TargetAt(e) is not { } target || DropHandler is null) return;
        e.Handled = true;
        bool copy = (e.KeyModifiers & (OperatingSystem.IsMacOS() ? KeyModifiers.Alt : KeyModifiers.Control)) != 0;
        await DropHandler(ids.ToList(), target.AlbumId, target.Path, copy);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_tree is not null) _tree.FolderRevealed -= OnFolderRevealed;
        _tree = DataContext as AlbumTreeViewModel;
        if (_tree is not null) _tree.FolderRevealed += OnFolderRevealed;
    }

    void OnAlbumDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: AlbumNode album }) album.DoubleClick();
        e.Handled = true;
    }

    void OnFolderDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: FolderNode folder }) folder.DoubleClick();
        e.Handled = true;
    }

    /// <summary>Scroll a revealed folder into view once its row has been realized.</summary>
    void OnFolderRevealed(FolderNode folder)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var row = this.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => ReferenceEquals(b.DataContext, folder));
            row?.BringIntoView();
        }, DispatcherPriority.Background);
    }
}
