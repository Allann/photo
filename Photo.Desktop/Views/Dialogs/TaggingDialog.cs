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

/// <summary>
/// Tag the given files (TaggingDialog.vue): tri-state checkboxes per tag, grouped, with create / rename / delete.
/// Closes with the resulting <c>List&lt;ATagFileState&gt;</c> (has_tags per file), or null.
/// </summary>
public sealed class TaggingDialog : ModalDialog
{
    static Loc L => Loc.Instance;

    readonly List<FileId> _fileIds;
    readonly SearchBox _search = new();
    readonly TextBlock _count = new() { Classes = { "caption" }, FontSize = 12 };
    readonly StackPanel _list = new();
    readonly Button _ok = new() { Classes = { "btn", "primary" } };
    readonly TextBlock _failed = new() { Classes = { "error" }, FontSize = 13, IsVisible = false };
    List<ATag> _tags = [];
    List<TagGroup> _groups = [];
    readonly HashSet<TagGroupId> _collapsed = [];
    // Initial state per tag: all files have it (selected) or some (intermediate).
    readonly HashSet<TagId> _initialSelected = [], _initialIntermediate = [];
    readonly HashSet<TagId> _selected = [], _intermediate = [];
    bool _loading = true;

    public TaggingDialog(IReadOnlyList<FileId> fileIds)
    {
        _fileIds = fileIds.ToList();
        Title = L.Get("tag.edit_tag");
        Width = 500;
        _search.PlaceholderText = L.Get("menu.tag.search");
        _search.TextChanged += (_, _) => Render();
        var frame = new Border { MinHeight = 192, MaxHeight = 480, Padding = new Thickness(8), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = new ScrollViewer { Content = _list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } };
        frame.Bind(Border.BackgroundProperty, frame.GetResourceObservable("Base100_30Brush"));
        frame.Bind(Border.BorderBrushProperty, frame.GetResourceObservable("BaseContent10Brush"));
        var cancel = new Button { Content = L.Get("msgbox.cancel"), Classes = { "btn" } };
        cancel.Click += (_, _) => Cancel();
        _ok.Content = L.Get("msgbox.ok");
        _ok.Click += async (_, _) => await Apply();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(_ok);
        var root = new StackPanel { Spacing = 12 };
        root.Children.Add(_search);
        root.Children.Add(_count);
        root.Children.Add(frame);
        root.Children.Add(_failed);
        root.Children.Add(buttons);
        Body = root;
        _ = Load(initial: true);
    }

    async Task Load(bool initial)
    {
        _loading = true;
        UpdateOk();
        long sort = UiSettings.Instance.Settings.CategorySort;
        try
        {
            var ids = _fileIds;
            var (tags, groups, counts) = await Task.Run(() => (ATag.GetAll(sort), TagGroups.GetAll(), ATag.GetSelectionCounts(ids)));
            _tags = tags;
            _groups = groups;
            if (initial)
            {
                foreach (var c in counts)
                {
                    if (c.Count >= _fileIds.Count) _initialSelected.Add(c.TagId);
                    else if (c.Count > 0) _initialIntermediate.Add(c.TagId);
                }
                _selected.UnionWith(_initialSelected);
                _intermediate.UnionWith(_initialIntermediate);
            }
            var valid = tags.Select(t => t.Id).ToHashSet();
            _selected.IntersectWith(valid);
            _intermediate.IntersectWith(valid);
            _failed.IsVisible = false;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to load tags: {e.Message}");
            _failed.Text = L.Get("tag.load_failed");
            _failed.IsVisible = true;
        }
        _loading = false;
        Render();
        UpdateOk();
    }

    void UpdateOk() => _ok.IsEnabled = !_loading && !_failed.IsVisible;

    void Render()
    {
        _list.Children.Clear();
        _count.Text = $"{L.Get("tag.title").ToUpperInvariant()} ({_tags.Count})";
        _count.IsVisible = _tags.Count > 0;
        var query = (_search.Text ?? "").Trim().ToLowerInvariant();
        bool any = false;
        foreach (var group in _groups)
        {
            var tags = _tags.Where(t => t.GroupId == group.Id && (query.Length == 0 || t.Name.ToLowerInvariant().Contains(query))).ToList();
            if (query.Length > 0 && tags.Count == 0) continue;
            any = true;
            bool expanded = query.Length > 0 || !_collapsed.Contains(group.Id);
            _list.Children.Add(GroupRow(group, tags.Count, expanded));
            if (!expanded) continue;
            foreach (var tag in tags) _list.Children.Add(TagRow(tag));
            if (tags.Count == 0)
                _list.Children.Add(new TextBlock { Text = L.Get("menu.tag.empty"), FontSize = 12, Opacity = 0.4, Margin = new Thickness(32, 6) });
        }
        if (!any)
            _list.Children.Add(new TextBlock { Text = L.Get("tag.not_found"), Opacity = 0.3, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 64) });
    }

    Control GroupRow(TagGroup group, int count, bool expanded)
    {
        var chevron = new IconButton { Icon = "arrow-right", Size = IconButtonSize.Small, IconRotation = expanded ? 90 : 0 };
        chevron.Click += (_, _) => Toggle(group.Id);
        var add = new IconButton { Icon = "plus", Size = IconButtonSize.Small, Tooltip = L.Get("msgbox.new_tag.title"), Classes = { "more" } };
        add.Click += async (_, _) => await NewTag(group);
        var label = new TextBlock { Text = group.Name, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var badge = new Border { Classes = { "badge" }, Child = new TextBlock { Text = Fmt.Number(count) }, Margin = new Thickness(4, 0) };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto") };
        grid.Children.Add(chevron);
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);
        Grid.SetColumn(badge, 2);
        grid.Children.Add(badge);
        Grid.SetColumn(add, 3);
        grid.Children.Add(add);
        var row = new Button { Classes = { "sidebar", "compact" }, Margin = new Thickness(0), Content = grid };
        row.Click += (_, _) => Toggle(group.Id);
        return row;
    }

    void Toggle(TagGroupId groupId)
    {
        if (!_collapsed.Remove(groupId)) _collapsed.Add(groupId);
        Render();
    }

    Control TagRow(ATag tag)
    {
        bool selected = _selected.Contains(tag.Id), intermediate = _intermediate.Contains(tag.Id) && !selected;
        var check = new CheckBox { IsChecked = selected ? true : intermediate ? null : false, IsThreeState = intermediate, MinWidth = 0, Margin = new Thickness(0, 0, 4, 0), IsHitTestVisible = false };
        var icon = new Icon { Kind = "tag", Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0) };
        var name = new TextBlock { Text = tag.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        if (selected)
        {
            name.Bind(TextBlock.ForegroundProperty, name.GetResourceObservable("PrimaryBrush"));
            icon.Bind(Icon.ForegroundProperty, icon.GetResourceObservable("PrimaryBrush"));
        }
        var count = new Border { Classes = { "badge" }, Child = new TextBlock { Text = Fmt.Number(tag.Count ?? 0) }, IsVisible = (tag.Count ?? 0) > 0, Margin = new Thickness(4, 0) };
        var rename = new IconButton { Icon = "edit", Size = IconButtonSize.Small, Tooltip = L.Get("menu.tag.rename"), Classes = { "more" } };
        rename.Click += async (_, e) =>
        {
            e.Handled = true;
            await Rename(tag);
        };
        var delete = new IconButton { Icon = "trash", Size = IconButtonSize.Small, Tooltip = L.Get("tag.delete_tag"), Classes = { "more" } };
        delete.Click += async (_, e) =>
        {
            e.Handled = true;
            await Delete(tag);
        };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto,Auto,Auto"), Margin = new Thickness(24, 0, 0, 0) };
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
        if (intermediate) row.Bind(Button.BackgroundProperty, row.GetResourceObservable("BaseContent5Brush"));
        row.Click += (_, _) => ToggleTag(tag.Id);
        return row;
    }

    /// <summary>Cycle unchecked → checked → (intermediate, when it started that way) → unchecked.</summary>
    void ToggleTag(TagId id)
    {
        if (_selected.Remove(id))
        {
            if (_initialIntermediate.Contains(id)) _intermediate.Add(id);
            else _intermediate.Remove(id);
        }
        else if (_intermediate.Contains(id)) _intermediate.Remove(id);
        else _selected.Add(id);
        Render();
    }

    async Task NewTag(TagGroup group)
    {
        var name = (await Services.Dialogs.Prompt(L.Get("msgbox.new_tag.title"), "", null, L.Get("msgbox.new_tag.ok")))?.Trim();
        if (string.IsNullOrEmpty(name)) return;
        var existing = _tags.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            Toast.Warning(L.T("menu.tag.exists_in", ("group", existing.GroupName)));
            _selected.Add(existing.Id);
            Render();
            return;
        }
        try
        {
            var created = await Task.Run(() => ATag.Add(name, group.Id));
            _selected.Add(created.Id);
            _collapsed.Remove(group.Id);
            AppEvents.Publish("tags-changed");
            await Load(initial: false);
        }
        catch (Exception e) { Toast.Error(e.Message); }
    }

    async Task Rename(ATag tag)
    {
        var name = (await Services.Dialogs.Prompt(L.Get("menu.tag.rename"), tag.Name))?.Trim();
        if (string.IsNullOrEmpty(name) || name == tag.Name) return;
        try
        {
            await Task.Run(() => ATag.Rename(tag.Id, name));
            AppEvents.Publish("tags-changed");
            await Load(initial: false);
        }
        catch (Exception e) { Toast.Error(e.Message); }
    }

    async Task Delete(ATag tag)
    {
        bool ok = await Services.Dialogs.Confirm(L.Get("msgbox.delete_tag.title"), L.T("msgbox.delete_tag.content", ("tag", tag.Name)), L.Get("msgbox.delete_tag.ok"), warning: true);
        if (!ok) return;
        try
        {
            await Task.Run(() => ATag.Delete(tag.Id));
            foreach (var set in new[] { _selected, _intermediate, _initialSelected, _initialIntermediate }) set.Remove(tag.Id);
            var ids = _fileIds;
            var states = await Task.Run(() => ATag.ApplyToFiles(ids, [], []));
            StatesChanged?.Invoke(states);
            AppEvents.Publish("tags-changed");
            await Load(initial: false);
        }
        catch (Exception e) { Toast.Error(e.Message); }
    }

    /// <summary>File tag flags changed without closing (a tag was deleted).</summary>
    public event Action<List<ATagFileState>>? StatesChanged;

    async Task Apply()
    {
        if (!_ok.IsEnabled) return;
        _ok.IsEnabled = false;
        var add = _selected.Where(id => !_initialSelected.Contains(id)).ToList();
        var remove = _tags.Select(t => t.Id).Where(id => !_selected.Contains(id) && !_intermediate.Contains(id)
                                                          && (_initialSelected.Contains(id) || _initialIntermediate.Contains(id))).ToList();
        try
        {
            var ids = _fileIds;
            var states = await Task.Run(() => ATag.ApplyToFiles(ids, add, remove));
            AppEvents.Publish("tags-changed");
            Close(states);
        }
        catch (Exception e)
        {
            Toast.Error(e.Message);
            _ok.IsEnabled = true;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.Source is not TextBox)
        {
            e.Handled = true;
            _ = Apply();
            return;
        }
        base.OnKeyDown(e);
    }
}
