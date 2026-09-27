using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.ViewModels.Panels;
using Photo.Desktop.Views.Panels;

namespace Photo.Desktop.Views.Dialogs;

public sealed record MoveToResult(AlbumId AlbumId, FolderId? FolderId, string FolderPath);

/// <summary>Pick a destination folder inside the library (MoveTo.vue).</summary>
public sealed class MoveToDialog : ModalDialog
{
    static Loc L => Loc.Instance;

    readonly AlbumTreeViewModel _tree = new(AlbumTreeMode.Destination);
    readonly Button _ok;

    public MoveToDialog(string title, string? okText = null, string? cancelText = null)
    {
        Title = title;
        Width = 500;
        var view = new AlbumTreeView { DataContext = _tree, Height = 400 };
        var cancel = new Button { Content = cancelText ?? L.Get("msgbox.cancel"), Classes = { "btn" } };
        cancel.Click += (_, _) => Cancel();
        _ok = new Button { Content = okText ?? L.Get("msgbox.ok"), Classes = { "btn", "primary" }, IsEnabled = false };
        _ok.Click += async (_, _) => await Confirm();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        if (cancel.Content is string { Length: > 0 }) buttons.Children.Add(cancel);
        buttons.Children.Add(_ok);
        var root = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        root.Children.Add(view);
        Body = root;
        _tree.PropertyChanged += (_, _) => _ok.IsEnabled = CanConfirm;
        Closed += _ => _tree.Dispose();
        _ = _tree.Load();
    }

    bool CanConfirm => _tree.DestAlbumId is not null && !_tree.DestAlbumSelected && !string.IsNullOrEmpty(_tree.DestFolderPath);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = Confirm();
            return;
        }
        base.OnKeyDown(e);
    }

    async Task Confirm()
    {
        if (!CanConfirm) return;
        if (_tree.DestAlbumId is not { } albumId) return;
        string path = _tree.DestFolderPath!;
        var folder = await Task.Run(() => { try { return FileOperations.SelectFolder(albumId, path); } catch { return null; } });
        Close(new MoveToResult(albumId, folder?.Id, folder?.Path ?? path));
    }
}
