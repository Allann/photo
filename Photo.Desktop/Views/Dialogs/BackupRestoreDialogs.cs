using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.Views.Dialogs;

static class DialogParts
{
    public static Border Frame(Control child, double height)
    {
        var b = new Border { Height = height, Padding = new Thickness(4), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = new ScrollViewer { Content = child, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } };
        b.Bind(Border.BackgroundProperty, b.GetResourceObservable("Base300_30Brush"));
        b.Bind(Border.BorderBrushProperty, b.GetResourceObservable("BaseContent5Brush"));
        return b;
    }

    public static StackPanel Buttons(params Button[] buttons)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        foreach (var b in buttons) panel.Children.Add(b);
        return panel;
    }

    public static readonly FilePickerFileType Zip = new("ZIP Archive") { Patterns = ["*.zip"] };
}

/// <summary>Back up library databases to a zip (BackupDialog.vue).</summary>
public sealed class BackupDialog : ModalDialog
{
    static Loc L => Loc.Instance;
    readonly List<DbStorageInfo> _libraries;
    readonly HashSet<string> _selected;
    readonly StackPanel _list = new();
    readonly CheckBox _all = new();
    readonly TextBlock _size = new() { FontSize = 13, Opacity = 0.3, VerticalAlignment = VerticalAlignment.Center };
    readonly Button _ok = new() { Classes = { "btn", "primary" } };
    bool _busy;

    public BackupDialog()
    {
        Title = L.Get("settings.database.backup_dialog_title");
        Width = 500;
        try { _libraries = Storage.GetDbStorageInfo(); }
        catch { _libraries = []; }
        _selected = _libraries.Select(l => l.LibraryId).ToHashSet();
        _all.Content = L.Get("settings.database.backup_select_all");
        _all.Click += (_, _) =>
        {
            if (_selected.Count == _libraries.Count) _selected.Clear();
            else _selected.UnionWith(_libraries.Select(l => l.LibraryId));
            Render();
        };
        var allRow = new DockPanel { Margin = new Thickness(4, 0) };
        DockPanel.SetDock(_size, Dock.Right);
        allRow.Children.Add(_size);
        allRow.Children.Add(_all);
        var cancel = new Button { Classes = { "btn", "ghost" }, Content = L.Get("msgbox.cancel") };
        cancel.Click += (_, _) => Cancel();
        _ok.Click += async (_, _) => await Backup();
        var root = new StackPanel { Spacing = 8 };
        root.Children.Add(new TextBlock { Text = L.Get("settings.database.backup_select_hint"), FontSize = 13, Opacity = 0.4, TextWrapping = TextWrapping.Wrap });
        root.Children.Add(allRow);
        root.Children.Add(DialogParts.Frame(_list, 220));
        root.Children.Add(DialogParts.Buttons(cancel, _ok));
        Body = root;
        Render();
    }

    void Render()
    {
        _list.Children.Clear();
        foreach (var lib in _libraries)
        {
            var id = lib.LibraryId;
            var check = new CheckBox { IsChecked = _selected.Contains(id), Content = new TextBlock { Text = lib.LibraryName, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis } };
            check.Click += (_, _) =>
            {
                if (!_selected.Remove(id)) _selected.Add(id);
                Render();
            };
            var size = new TextBlock { Text = Fmt.FileSize(lib.DbFileSize), FontSize = 12, Opacity = 0.3, VerticalAlignment = VerticalAlignment.Center };
            var row = new DockPanel { Margin = new Thickness(8, 4) };
            DockPanel.SetDock(size, Dock.Right);
            row.Children.Add(size);
            row.Children.Add(check);
            _list.Children.Add(row);
        }
        _all.IsChecked = _selected.Count == _libraries.Count && _libraries.Count > 0 ? true : _selected.Count == 0 ? false : null;
        long total = _libraries.Where(l => _selected.Contains(l.LibraryId)).Sum(l => l.DbFileSize);
        _size.Text = L.T("settings.database.backup_estimated_size", ("size", Fmt.FileSize(total)));
        _ok.Content = L.Get(_busy ? "settings.database.backup_creating" : "settings.database.backup");
        _ok.IsEnabled = _selected.Count > 0 && !_busy;
    }

    async Task Backup()
    {
        if (_selected.Count == 0 || _busy) return;
        var dest = await Services.Dialogs.SaveFile(L.Get("settings.database.backup_dialog_title"), $"Photo-backup-{DateTime.Now:yyyy-MM-dd}.zip", [DialogParts.Zip]);
        if (dest is null) return;
        _busy = true;
        Render();
        try
        {
            var ids = _selected.ToList();
            var result = await Task.Run(() => Storage.BackupDatabases(ids, dest));
            Toast.Success(L.T("settings.database.backup_success", ("path", result.FilePath), ("size", Fmt.FileSize(result.FileSize))));
            Close(true);
        }
        catch (Exception e) { Toast.Error(e.Message); }
        finally
        {
            _busy = false;
            Render();
        }
    }

    public override void Cancel()
    {
        if (!_busy) base.Cancel();
    }
}

/// <summary>Restore library databases from a backup zip (RestoreDialog.vue). Closes with true when libraries changed.</summary>
public sealed class RestoreDialog : ModalDialog
{
    static Loc L => Loc.Instance;
    readonly StackPanel _content = new() { Spacing = 8 };
    readonly Button _ok = new() { Classes = { "btn", "primary" } };
    readonly HashSet<string> _existing;
    readonly Dictionary<string, bool> _selections = new();
    BackupMetaData? _meta;
    string _path = "";
    bool _busy;

    public RestoreDialog()
    {
        Title = L.Get("settings.database.restore_dialog_title");
        Width = 500;
        try { _existing = AppConfig.Load().Libraries.Select(l => l.Name).ToHashSet(); }
        catch { _existing = []; }
        var cancel = new Button { Classes = { "btn", "ghost" }, Content = L.Get("msgbox.cancel") };
        cancel.Click += (_, _) => Cancel();
        _ok.Click += async (_, _) => await Restore();
        var root = new StackPanel { Spacing = 8 };
        root.Children.Add(_content);
        root.Children.Add(DialogParts.Buttons(cancel, _ok));
        Body = root;
        Render();
    }

    void Render()
    {
        _content.Children.Clear();
        var pick = new Button { Classes = { "btn" }, Content = L.Get("settings.database.restore_select_file"), HorizontalAlignment = HorizontalAlignment.Left };
        pick.Click += async (_, _) => await SelectFile();
        _content.Children.Add(pick);
        if (_meta is not null)
        {
            _content.Children.Add(new TextBlock { Text = L.T("settings.database.restore_file_info", ("path", Path.GetFileName(_path))), FontSize = 13, Opacity = 0.6, TextWrapping = TextWrapping.Wrap });
            _content.Children.Add(new TextBlock
            {
                Text = L.T("settings.database.restore_libraries", ("count", _meta.Libraries.Count), ("size", Fmt.FileSize(_meta.Libraries.Sum(l => l.DbSize)))),
                FontSize = 13, Opacity = 0.4,
            });
            var list = new StackPanel();
            foreach (var lib in _meta.Libraries)
            {
                var name = lib.Name;
                bool isNew = !_existing.Contains(name);
                var check = new CheckBox { IsChecked = _selections.GetValueOrDefault(name), Content = new TextBlock { Text = name, FontSize = 13 } };
                check.Click += (_, _) =>
                {
                    _selections[name] = !_selections.GetValueOrDefault(name);
                    Render();
                };
                var tag = new TextBlock { Text = L.Get(isNew ? "settings.database.restore_new_library" : "settings.database.restore_conflict"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
                tag.Bind(TextBlock.ForegroundProperty, tag.GetResourceObservable(isNew ? "SuccessBrush" : "WarningBrush"));
                var size = new TextBlock { Text = Fmt.FileSize(lib.DbSize), FontSize = 12, Opacity = 0.3, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
                var row = new DockPanel { Margin = new Thickness(8, 4) };
                DockPanel.SetDock(size, Dock.Right);
                DockPanel.SetDock(tag, Dock.Right);
                row.Children.Add(size);
                row.Children.Add(tag);
                row.Children.Add(check);
                list.Children.Add(row);
            }
            _content.Children.Add(DialogParts.Frame(list, 200));
            _content.Children.Add(new TextBlock { Text = L.Get("settings.database.restore_note"), FontSize = 12, Opacity = 0.4, TextWrapping = TextWrapping.Wrap });
        }
        int count = _selections.Count(s => s.Value);
        _ok.Content = L.Get(_busy ? "settings.database.restore_restoring" : "settings.database.restore");
        _ok.IsEnabled = _meta is not null && count > 0 && !_busy;
    }

    async Task SelectFile()
    {
        var path = await Services.Dialogs.PickFile(L.Get("settings.database.restore_select_file"), [DialogParts.Zip]);
        if (path is null) return;
        try
        {
            _meta = await Task.Run(() => Storage.ParseBackupFile(path));
            _path = path;
            _selections.Clear();
            foreach (var lib in _meta.Libraries) _selections[lib.Name] = true;
        }
        catch (Exception e) { Toast.Error(e.Message); }
        Render();
    }

    async Task Restore()
    {
        if (_meta is null || _busy) return;
        _busy = true;
        Render();
        try
        {
            var selections = _selections.Where(s => s.Value).Select(s => new RestoreSelection { LibraryName = s.Key, ShouldRename = _existing.Contains(s.Key) }).ToList();
            var path = _path;
            var result = await Task.Run(() => Storage.RestoreDatabases(path, selections));
            Toast.Success(L.T("settings.database.restore_success", ("count", result.RestoredCount), ("names", string.Join(", ", result.RestoredNames))));
            AppEvents.Publish("libraries-changed");
            Close(true);
        }
        catch (Exception e) { Toast.Error(e.Message); }
        finally
        {
            _busy = false;
            Render();
        }
    }

    public override void Cancel()
    {
        if (!_busy) base.Cancel();
    }
}
