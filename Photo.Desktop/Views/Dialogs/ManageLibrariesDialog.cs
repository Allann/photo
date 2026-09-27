using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.Views.Dialogs;

/// <summary>
/// Add / rename / hide / reorder / remove libraries (ManageLibraries.vue).
/// Closes with the id of the library to switch to, or null.
/// </summary>
public sealed class ManageLibrariesDialog : ModalDialog
{
    static Loc L => Loc.Instance;

    readonly StackPanel _list = new() { Margin = new Thickness(4) };
    readonly TextBlock _header = new() { Classes = { "panel-title" } };
    readonly IconButton _add = new() { Icon = "plus", Size = IconButtonSize.Small };
    readonly Button _ok = new() { Classes = { "btn", "primary" } };
    readonly Dictionary<string, LibraryInfo?> _stats = new();
    readonly HashSet<string> _statsLoading = [];
    List<CatalogLibrary> _libraries = [];
    string _currentId = "";
    string? _selectedId;
    bool _switched;

    public ManageLibrariesDialog()
    {
        Title = L.Get("msgbox.manage_libraries.title");
        Width = 600;
        _add.Tooltip = L.Get("msgbox.manage_libraries.add_new");
        _add.Click += async (_, _) => await AddLibrary();
        var headerRow = new DockPanel { Margin = new Thickness(8, 8, 8, 4) };
        DockPanel.SetDock(_add, Dock.Right);
        headerRow.Children.Add(_add);
        headerRow.Children.Add(_header);
        var scroll = new ScrollViewer { Content = _list, Height = 320, HorizontalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        var box = new DockPanel();
        DockPanel.SetDock(headerRow, Dock.Top);
        box.Children.Add(headerRow);
        box.Children.Add(scroll);
        var frame = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = box };
        frame.Bind(Border.BackgroundProperty, frame.GetResourceObservable("Base300_30Brush"));
        frame.Bind(Border.BorderBrushProperty, frame.GetResourceObservable("BaseContent5Brush"));

        _ok.Content = L.Get("msgbox.manage_libraries.switch_to");
        _ok.Click += (_, _) => Confirm();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(_ok);
        var root = new StackPanel();
        root.Children.Add(frame);
        root.Children.Add(buttons);
        Body = root;
        Reload();
    }

    void Reload()
    {
        try
        {
            var config = AppConfig.Load();
            _libraries = config.Libraries;
            _currentId = config.CurrentLibraryId;
        }
        catch (Exception e) { Log.Error($"Failed to load libraries: {e.Message}"); }
        _selectedId ??= _currentId;
        if (_libraries.All(l => l.Id != _selectedId)) _selectedId = _currentId;
        foreach (var lib in _libraries) _ = LoadStats(lib.Id);
        Render();
    }

    async Task LoadStats(string id, bool force = false)
    {
        if (!force && (_stats.ContainsKey(id) || !_statsLoading.Add(id))) return;
        _statsLoading.Add(id);
        var info = await Task.Run(() => { try { return AppConfig.GetLibraryInfo(id); } catch { return null; } });
        _statsLoading.Remove(id);
        _stats[id] = info;
        Render();
    }

    void Render()
    {
        _header.Text = $"{L.Get("msgbox.manage_libraries.libraries")} ({_libraries.Count})";
        _add.IsEnabled = _libraries.Count < Math.Max(1, UiSettings.Instance.Main.MaxLibraryCount);
        _add.Tooltip = _add.IsEnabled ? L.Get("msgbox.manage_libraries.add_new") : L.Get("msgbox.manage_libraries.max_limit_reached");
        _list.Children.Clear();
        foreach (var library in _libraries)
        {
            var lib = library;
            bool current = lib.Id == _currentId;
            var row = new Button { Classes = { "sidebar", "media" }, Margin = new Thickness(0) };
            row.Classes.Set("selected", lib.Id == _selectedId);
            row.Click += (_, _) =>
            {
                _selectedId = lib.Id;
                Render();
            };
            row.DoubleTapped += (_, _) =>
            {
                _selectedId = lib.Id;
                Confirm();
            };

            var name = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            var icon = new Icon { Kind = "photo-all", Width = 16, Height = 16 };
            var label = new TextBlock { Text = lib.Name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            if (current)
            {
                icon.Bind(Icon.ForegroundProperty, icon.GetResourceObservable("PrimaryBrush"));
                label.Bind(TextBlock.ForegroundProperty, label.GetResourceObservable("PrimaryBrush"));
            }
            else if (lib.Hidden)
            {
                icon.Opacity = label.Opacity = 0.4;
            }
            name.Children.Add(icon);
            name.Children.Add(label);
            if (lib.Id == "default") name.Children.Add(Chip(L.Get("msgbox.manage_libraries.default")));
            if (lib.Hidden) name.Children.Add(Chip(L.Get("msgbox.manage_libraries.hidden")));

            var stats = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1, Margin = new Thickness(8, 0) };
            if (_stats.TryGetValue(lib.Id, out var info) && info is not null)
            {
                stats.Children.Add(Stat(L.T("statusbar.files_summary", ("count", Fmt.Number(info.FileCount)), ("size", Fmt.FileSize(info.TotalSize)))));
                if (info.ThumbCacheSize > 0) stats.Children.Add(Stat(L.T("msgbox.manage_libraries.cache_size", ("size", Fmt.FileSize(info.ThumbCacheSize)))));
            }
            else if (_statsLoading.Contains(lib.Id)) stats.Children.Add(Stat(L.Get("msgbox.manage_libraries.calculating_stats")));
            else if (_stats.ContainsKey(lib.Id)) stats.Children.Add(Stat(L.Get("msgbox.manage_libraries.unable_to_load")));

            var more = new IconButton { Icon = "more", Size = IconButtonSize.Small, Classes = { "more" } };
            more.Click += (_, e) =>
            {
                e.Handled = true;
                Menus.Show(more, LibraryMenu(lib));
            };
            row.ContextRequested += (_, e) =>
            {
                e.Handled = true;
                Menus.Show(row, LibraryMenu(lib), atPointer: true);
            };
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Margin = new Thickness(4, 0) };
            Grid.SetColumn(stats, 1);
            Grid.SetColumn(more, 2);
            grid.Children.Add(name);
            grid.Children.Add(stats);
            grid.Children.Add(more);
            row.Content = grid;
            _list.Children.Add(row);
        }
        _ok.IsEnabled = _selectedId is not null;
    }

    static Border Chip(string text)
    {
        var b = new Border
        {
            Padding = new Thickness(6, 0), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = text.ToUpperInvariant(), FontSize = 10, FontWeight = FontWeight.Bold, Opacity = 0.4 },
        };
        b.Bind(Border.BorderBrushProperty, b.GetResourceObservable("BaseContent5Brush"));
        return b;
    }

    static TextBlock Stat(string text) => new() { Text = text, FontSize = 12, Opacity = 0.4, TextAlignment = TextAlignment.Right, MaxWidth = 192, TextTrimming = TextTrimming.CharacterEllipsis };

    List<MenuSpec> LibraryMenu(CatalogLibrary lib)
    {
        bool isDefault = lib.Id == "default";
        int index = _libraries.IndexOf(lib);
        return
        [
            new(L.Get("msgbox.manage_libraries.rename"), () => _ = Rename(lib)) { Icon = "edit" },
            new(L.Get("msgbox.manage_libraries.reorder"))
            {
                Icon = "order",
                Children =
                [
                    new MenuSpec(L.Get("menu.album.move_up"), () => Move(lib, -1)) { Icon = "arrow-up", Disabled = index <= 0 },
                    new MenuSpec(L.Get("menu.album.move_down"), () => Move(lib, 1)) { Icon = "arrow-down", Disabled = index >= _libraries.Count - 1 },
                ],
            },
            new(L.Get("msgbox.manage_libraries.clean_cache"), () => _ = CleanCache(lib)) { Icon = "bolt" },
            new(L.Get(lib.Hidden ? "msgbox.manage_libraries.show" : "msgbox.manage_libraries.hide"), () => ToggleHidden(lib))
                { Icon = lib.Hidden ? "eye" : "eye-off", Disabled = isDefault },
            MenuSpec.Separator,
            new(L.Get("msgbox.manage_libraries.remove"), () => _ = Remove(lib)) { Icon = "trash", Disabled = isDefault, Danger = true },
        ];
    }

    static string? ValidateName(string text) =>
        text.Trim().Length == 0 || !Fmt.IsValidFileName(text.Trim()) ? L.Get("msgbox.file_name_invalid") : null;

    async Task AddLibrary()
    {
        if (!_add.IsEnabled) return;
        var result = await Services.Dialogs.MessageBox(new MessageBoxOptions
        {
            Title = L.Get("msgbox.manage_libraries.add_new"),
            ShowInput = true,
            InputPlaceholder = L.Get("msgbox.manage_libraries.placeholder"),
            OkText = L.Get("msgbox.manage_libraries.add"),
            Validator = ValidateName,
            OnOk = async r =>
            {
                var name = r.Input.Trim();
                try
                {
                    var created = await Task.Run(() => AppConfig.AddLibrary(name));
                    _selectedId = created.Id;
                    return null;
                }
                catch (Exception e) { return e.Message; }
            },
        });
        if (result.IsOk) Reload();
    }

    async Task Rename(CatalogLibrary lib)
    {
        var name = await Services.Dialogs.Prompt(L.Get("msgbox.manage_libraries.rename"), lib.Name, L.Get("msgbox.manage_libraries.placeholder"));
        name = name?.Trim();
        if (string.IsNullOrEmpty(name) || name == lib.Name) return;
        if (ValidateName(name) is { } error)
        {
            Toast.Error(error);
            return;
        }
        try
        {
            AppConfig.EditLibrary(lib.Id, name);
            Reload();
        }
        catch (Exception e) { Toast.Error(e.Message); }
    }

    void Move(CatalogLibrary lib, int delta)
    {
        int index = _libraries.IndexOf(lib), target = index + delta;
        if (index < 0 || target < 0 || target >= _libraries.Count) return;
        var ids = _libraries.Select(l => l.Id).ToList();
        ids.RemoveAt(index);
        ids.Insert(target, lib.Id);
        try { AppConfig.ReorderLibraries(ids); }
        catch (Exception e) { Log.Error(e.Message); }
        Reload();
    }

    void ToggleHidden(CatalogLibrary lib)
    {
        try { AppConfig.HideLibrary(lib.Id, !lib.Hidden); }
        catch (Exception e) { Log.Error(e.Message); }
        Reload();
    }

    async Task CleanCache(CatalogLibrary lib)
    {
        try
        {
            var result = await Task.Run(() => AThumb.CleanUnusedCache(lib.Id));
            Toast.Success(L.T("msgbox.manage_libraries.cache_cleaned", ("count", Fmt.Number(result.FilesRemoved)), ("size", Fmt.FileSize(result.BytesFreed))));
            await LoadStats(lib.Id, force: true);
        }
        catch (Exception e) { Toast.Error(e.Message); }
    }

    async Task Remove(CatalogLibrary lib)
    {
        bool ok = await Services.Dialogs.Confirm(L.Get("msgbox.remove_library.title"), L.T("msgbox.remove_library.content", ("library", lib.Name)),
            L.Get("msgbox.remove_library.ok"), warning: true);
        if (!ok) return;
        bool wasCurrent = lib.Id == _currentId;
        try { await Task.Run(() => AppConfig.RemoveLibrary(lib.Id)); }
        catch (Exception e)
        {
            Toast.Error(e.Message);
            return;
        }
        _stats.Remove(lib.Id);
        Reload();
        // Removing the active library makes the backend switch; the shell must reload.
        if (wasCurrent)
        {
            _switched = true;
            Close(_currentId);
        }
    }

    void Confirm()
    {
        if (_selectedId is not null && _selectedId != LibrarySession.Current.LibraryId) Close(_selectedId);
        else Close(_switched ? _currentId : null);
    }
}
