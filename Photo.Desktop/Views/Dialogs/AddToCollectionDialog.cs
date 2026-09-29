using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.Views.Dialogs;

public sealed record CollectionsApplied(IReadOnlyList<FileId> FileIds, IReadOnlySet<FileId> AddedFileIds, IReadOnlySet<FileId> SkippedFileIds,
    IReadOnlyList<CollectionId> RemovedCollectionIds, int Failed);

/// <summary>Add / remove files to collections (AddToCollectionDialog.vue). Closes with <see cref="CollectionsApplied"/> or null.</summary>
public sealed class AddToCollectionDialog : ModalDialog
{
    static Loc L => Loc.Instance;

    readonly List<FileId> _fileIds;
    readonly SearchBox _search = new();
    readonly TextBlock _header = new() { Classes = { "caption" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    readonly IconButton _add = new() { Icon = "plus", Size = IconButtonSize.Small };
    readonly StackPanel _list = new();
    readonly Button _ok = new() { Classes = { "btn", "primary" } };
    List<ACollection> _collections = [];
    readonly HashSet<CollectionId> _initialSelected = [], _initialIntermediate = [];
    readonly Dictionary<CollectionId, bool> _changes = new(); // true = add, false = remove

    /// <summary>A collection was deleted from inside the dialog.</summary>
    public event Action<CollectionId>? CollectionDeleted;

    public AddToCollectionDialog(IReadOnlyList<FileId> fileIds)
    {
        _fileIds = fileIds.Distinct().ToList();
        Title = L.Get("collection.edit_collections");
        Width = 500;
        _search.PlaceholderText = L.Get("collection.search");
        _search.TextChanged += (_, _) => Render();
        _add.Tooltip = L.Get("collection.add");
        _add.Click += async (_, _) => await NewCollection();
        var headerRow = new DockPanel();
        DockPanel.SetDock(_add, Dock.Right);
        headerRow.Children.Add(_add);
        headerRow.Children.Add(_header);
        var frame = new Border { MinHeight = 192, MaxHeight = 480, Padding = new Thickness(8), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = new ScrollViewer { Content = _list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } };
        frame.Bind(Border.BackgroundProperty, frame.GetResourceObservable("Base100_30Brush"));
        frame.Bind(Border.BorderBrushProperty, frame.GetResourceObservable("BaseContent10Brush"));
        var cancel = new Button { Content = L.Get("msgbox.cancel"), Classes = { "btn" } };
        cancel.Click += (_, _) => Cancel();
        _ok.Content = L.Get("msgbox.ok");
        _ok.Click += async (_, _) => await Apply();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(_ok);
        var root = new StackPanel { Spacing = 12 };
        root.Children.Add(_search);
        root.Children.Add(headerRow);
        root.Children.Add(frame);
        root.Children.Add(buttons);
        Body = root;
        _ = Load(initial: true);
    }

    async Task Load(bool initial)
    {
        try
        {
            var ids = _fileIds;
            var (list, counts) = await Task.Run(() => (ACollection.List(), ACollection.GetSelectionCounts(ids)));
            // The Community Collection is filled only by sharing, so it is not offered here.
            _collections = list.Where(c => !c.IsProtected).ToList();
            if (initial)
            {
                foreach (var c in counts)
                {
                    if (c.Count >= _fileIds.Count) _initialSelected.Add(c.CollectionId);
                    else if (c.Count > 0) _initialIntermediate.Add(c.CollectionId);
                }
            }
            var valid = list.Select(c => c.Id).ToHashSet();
            foreach (var id in _changes.Keys.Where(id => !valid.Contains(id)).ToList()) _changes.Remove(id);
        }
        catch (Exception e) { Log.Error($"Failed to load collections: {e.Message}"); }
        Render();
    }

    bool IsSelected(CollectionId id) => _changes.TryGetValue(id, out var add) ? add : _initialSelected.Contains(id);
    bool IsIntermediate(CollectionId id) => !_changes.ContainsKey(id) && _initialIntermediate.Contains(id);

    void Toggle(CollectionId id)
    {
        if (_fileIds.Count == 0) return;
        bool hadAny = _initialSelected.Contains(id) || _initialIntermediate.Contains(id);
        if (_changes.TryGetValue(id, out var add))
        {
            if (add && hadAny) _changes[id] = false;
            else _changes.Remove(id);
        }
        else _changes[id] = !IsSelected(id);
        Render();
    }

    void Render()
    {
        _list.Children.Clear();
        _header.Text = $"{L.Get("collection.title").ToUpperInvariant()} ({_collections.Count})";
        _add.IsEnabled = _collections.Count < Math.Max(1, UiSettings.Instance.Main.MaxCollectionCount);
        var query = (_search.Text ?? "").Trim().ToLowerInvariant();
        var visible = _collections.Where(c => query.Length == 0 || c.Name.ToLowerInvariant().Contains(query)).ToList();
        foreach (var collection in visible) _list.Children.Add(Row(collection));
        if (visible.Count == 0)
            _list.Children.Add(new TextBlock { Text = L.Get("collection.not_found"), Opacity = 0.3, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 40) });
        _ok.IsEnabled = _changes.Count > 0;
    }

    Control Row(ACollection c)
    {
        bool selected = IsSelected(c.Id), intermediate = IsIntermediate(c.Id);
        var check = new CheckBox { IsChecked = selected ? true : intermediate ? null : false, IsThreeState = intermediate, MinWidth = 0, Margin = new Thickness(0, 0, 4, 0), IsHitTestVisible = false };
        var icon = new Icon { Kind = "bookmark", Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0) };
        var name = new TextBlock { Text = c.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        if (selected)
        {
            name.Bind(TextBlock.ForegroundProperty, name.GetResourceObservable("PrimaryBrush"));
            icon.Bind(Icon.ForegroundProperty, icon.GetResourceObservable("PrimaryBrush"));
        }
        var count = new Border { Classes = { "badge" }, Child = new TextBlock { Text = Fmt.Number(c.Count) }, IsVisible = c.Count > 0, Margin = new Thickness(4, 0) };
        var rename = new IconButton { Icon = "edit", Size = IconButtonSize.Small, Tooltip = L.Get("collection.rename"), Classes = { "more" } };
        rename.Click += async (_, e) =>
        {
            e.Handled = true;
            await Rename(c);
        };
        var delete = new IconButton { Icon = "trash", Size = IconButtonSize.Small, Tooltip = L.Get("collection.delete"), Classes = { "more" } };
        delete.Click += async (_, e) =>
        {
            e.Handled = true;
            await Delete(c);
        };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto,Auto,Auto") };
        grid.Children.Add(check);
        Grid.SetColumn(icon, 1);
        grid.Children.Add(icon);
        Grid.SetColumn(name, 2);
        grid.Children.Add(name);
        Grid.SetColumn(count, 3);
        grid.Children.Add(count);
        Grid.SetColumn(rename, 4);
        grid.Children.Add(rename);
        Grid.SetColumn(delete, 5);
        grid.Children.Add(delete);
        var row = new Button { Classes = { "sidebar", "compact" }, Margin = new Thickness(0), Content = grid };
        row.Click += (_, _) => Toggle(c.Id);
        return row;
    }

    async Task NewCollection()
    {
        var name = (await Services.Dialogs.Prompt(L.Get("collection.add"), L.T("collection.default_name", ("index", _collections.Count + 1)),
            L.Get("collection.enter_new_collection_name")))?.Trim();
        if (string.IsNullOrEmpty(name)) return;
        try
        {
            var created = await Task.Run(() => ACollection.Create(name));
            _changes[created.Id] = true;
            AppEvents.Publish("collections-changed");
            await Load(initial: false);
        }
        catch (Exception e)
        {
            Toast.Error(e.Message.Contains("already exists") ? L.Get("collection.name_exists") : L.Get("collection.name_save_failed"));
        }
    }

    async Task Rename(ACollection c)
    {
        var name = (await Services.Dialogs.Prompt(L.Get("collection.rename"), c.Name, L.Get("collection.enter_new_collection_name")))?.Trim();
        if (string.IsNullOrEmpty(name) || name == c.Name) return;
        try
        {
            await Task.Run(() => ACollection.Rename(c.Id, name));
            AppEvents.Publish("collections-changed");
            await Load(initial: false);
        }
        catch (Exception e)
        {
            Toast.Error(e.Message.Contains("already exists") ? L.Get("collection.name_exists") : L.Get("collection.name_save_failed"));
        }
    }

    async Task Delete(ACollection c)
    {
        bool ok = await Services.Dialogs.Confirm(L.Get("collection.delete_confirm_title"), L.T("collection.delete_confirm_message", ("name", c.Name)),
            L.Get("collection.delete_confirm_ok"), warning: true);
        if (!ok) return;
        try { await Task.Run(() => ACollection.Delete(c.Id)); }
        catch (Exception e)
        {
            Toast.Error(e.Message);
            return;
        }
        _changes.Remove(c.Id);
        _initialSelected.Remove(c.Id);
        _initialIntermediate.Remove(c.Id);
        AppEvents.Publish("collections-changed");
        AppEvents.Publish("collection-deleted", c.Id);
        CollectionDeleted?.Invoke(c.Id);
        await Load(initial: false);
    }

    async Task Apply()
    {
        if (_changes.Count == 0 || _fileIds.Count == 0) return;
        _ok.IsEnabled = false;
        var ids = _fileIds;
        var changes = _changes.ToList();
        var (added, skipped, removed, failed) = await Task.Run(() =>
        {
            var a = new HashSet<FileId>();
            var s = new HashSet<FileId>();
            var r = new List<CollectionId>();
            int f = 0;
            foreach (var (collectionId, add) in changes)
            {
                try
                {
                    if (add)
                    {
                        var (addedIds, skippedIds) = ACollection.AddFiles(collectionId, ids);
                        a.UnionWith(addedIds);
                        s.UnionWith(skippedIds);
                    }
                    else
                    {
                        ACollection.RemoveFiles(collectionId, ids);
                        r.Add(collectionId);
                    }
                }
                catch { f++; }
            }
            s.ExceptWith(a);
            return (a, s, r, f);
        });
        AppEvents.Publish("collections-changed");
        Close(new CollectionsApplied(ids, added, skipped, removed, failed));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.Source is not TextBox && _ok.IsEnabled)
        {
            e.Handled = true;
            _ = Apply();
            return;
        }
        base.OnKeyDown(e);
    }
}
