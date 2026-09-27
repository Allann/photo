using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;
using Photo.Desktop.Views.Dialogs;

namespace Photo.Desktop.ViewModels.Panels;

/// <summary>Tags panel (Tag.vue): tag groups with their tags, search, create/rename/move/delete.</summary>
public sealed partial class TagPanelViewModel : PanelViewModel
{
    List<ATag> _tags = [];
    List<TagGroup> _groups = [];
    Dictionary<TagId, long> _counts = new();
    List<SidebarNode> _roots = [];
    int _request;

    public ObservableCollection<SidebarNode> Rows { get; } = [];
    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty] public partial int TagCount { get; set; }
    [ObservableProperty] public partial bool IsEmpty { get; set; }
    [ObservableProperty] public partial bool Failed { get; set; }

    public TagPanelViewModel()
    {
        On("tags-changed", _ => _ = Load());
        Settings.Settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GeneralSettings.CategorySort)) _ = Load();
        };
    }

    partial void OnSearchChanged(string value) => BuildRows();

    public override void OnActivated() => _ = Load();

    async Task Load()
    {
        int request = ++_request;
        long sort = Settings.Settings.CategorySort;
        try
        {
            var (tags, counts, groups) = await Task.Run(() => (ATag.GetAll(sort), ATag.GetCounts(), TagGroups.GetAll()));
            if (request != _request) return;
            _tags = tags;
            _counts = counts;
            _groups = groups;
            Failed = false;
            var tagState = State.Tag;
            bool validTag = tags.Any(t => t.Id == tagState.Id);
            bool validGroup = groups.Any(g => g.Id == tagState.GroupId);
            if (!validTag && !validGroup && groups.FirstOrDefault(g => g.IsDefault) is { } fallback)
            {
                tagState.Id = null;
                tagState.GroupId = fallback.Id;
            }
            tagState.CollapsedGroupIds = tagState.CollapsedGroupIds.Where(id => groups.Any(g => g.Id == id)).ToList();
            if (tags.FirstOrDefault(t => t.Id == tagState.Id) is { } selected) tagState.CollapsedGroupIds.Remove(selected.GroupId);
            LibrarySession.Current.Save();
        }
        catch
        {
            if (request == _request) Failed = true;
        }
        TagCount = _tags.Count;
        BuildRows();
    }

    bool IsExpanded(TagGroupId groupId) => Search.Trim().Length > 0 || !State.Tag.CollapsedGroupIds.Contains(groupId);

    void BuildRows()
    {
        var query = Search.Trim().ToLowerInvariant();
        var byGroup = _tags.GroupBy(t => t.GroupId).ToDictionary(g => g.Key, g => g.ToList());
        var roots = new List<SidebarNode>();
        var tagState = State.Tag;
        var selectedTag = _tags.FirstOrDefault(t => t.Id == tagState.Id);
        foreach (var group in _groups)
        {
            var all = byGroup.GetValueOrDefault(group.Id) ?? [];
            bool groupMatch = group.Name.ToLowerInvariant().Contains(query);
            var tags = groupMatch ? all : all.Where(t => t.Name.ToLowerInvariant().Contains(query)).ToList();
            if (query.Length > 0 && !groupMatch && tags.Count == 0) continue;
            var node = new SidebarNode
            {
                Key = $"g{group.Id}",
                Label = group.Name,
                Count = group.Count,
                Expandable = true,
                IsExpanded = IsExpanded(group.Id),
                IsSelected = tagState.GroupId == group.Id,
                ShowDot = !IsExpanded(group.Id) && selectedTag?.GroupId == group.Id,
                Tag = group,
                OnClick = _ => SelectGroup(group),
                Menu = () => GroupMenu(group),
            };
            foreach (var tag in tags)
            {
                node.Children.Add(new SidebarNode
                {
                    Key = $"t{tag.Id}",
                    Label = tag.Name,
                    Icon = "tag",
                    Count = _counts.GetValueOrDefault(tag.Id),
                    Level = 1,
                    IsSelected = tagState.Id == tag.Id,
                    Tag = tag,
                    OnClick = _ => SelectTag(tag),
                    Menu = () => TagMenu(tag),
                });
            }
            if (tags.Count == 0)
                node.Children.Add(new SidebarNode { Key = $"e{group.Id}", Label = L.Get("menu.tag.empty"), Level = 1, Tag = "empty" });
            node.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(SidebarNode.IsExpanded) || Search.Trim().Length > 0) return;
                if (node.IsExpanded) State.Tag.CollapsedGroupIds.Remove(group.Id);
                else if (!State.Tag.CollapsedGroupIds.Contains(group.Id)) State.Tag.CollapsedGroupIds.Add(group.Id);
                LibrarySession.Current.Save();
                node.ShowDot = !node.IsExpanded && selectedTag?.GroupId == group.Id;
                NodeList.Rebuild(Rows, _roots);
            };
            roots.Add(node);
        }
        _roots = roots;
        IsEmpty = roots.Count == 0;
        Rows.Clear();
        NodeList.Rebuild(Rows, roots);
    }

    void SelectGroup(TagGroup group)
    {
        State.Tag.Id = null;
        State.Tag.GroupId = group.Id;
        BuildRows();
        Activate(new CountRequest("tag-group", group.Id.ToString()));
    }

    void SelectTag(ATag tag)
    {
        State.Tag.GroupId = null;
        State.Tag.Id = tag.Id;
        BuildRows();
        Activate(new CountRequest("tag", tag.Id.ToString()));
    }

    [RelayCommand]
    async Task NewGroup()
    {
        var name = await Dialogs.Prompt(L.Get("menu.tag.new_group"), "", L.Get("menu.tag.new_group"),
            validateFileName: false);
        if (string.IsNullOrWhiteSpace(name)) return;
        name = name.Trim();
        if (_groups.Any(g => g.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)))
        {
            Toast.Error(L.Get("menu.tag.name_exists"));
            return;
        }
        try
        {
            var id = await Task.Run(() => TagGroups.Save(null, name));
            Search = "";
            State.Tag.CollapsedGroupIds.Remove(id);
            await Load();
            if (_groups.FirstOrDefault(g => g.Id == id) is { } created) SelectGroup(created);
            AppEvents.Publish("tags-changed");
        }
        catch { Toast.Error(L.Get("tag.name_save_failed")); }
    }

    async Task NewTag(TagGroupId groupId)
    {
        var name = await Dialogs.Prompt(L.Get("msgbox.new_tag.title"), "", L.Get("msgbox.new_tag.title"));
        if (string.IsNullOrWhiteSpace(name)) return;
        name = name.Trim();
        if (_tags.Any(t => t.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)))
        {
            Toast.Error(L.Get("tag.name_exists"));
            return;
        }
        try
        {
            await Task.Run(() => ATag.Add(name, groupId));
            Search = "";
            State.Tag.CollapsedGroupIds.Remove(groupId);
            AppEvents.Publish("tags-changed");
        }
        catch { Toast.Error(L.Get("tag.name_save_failed")); }
    }

    static bool SameName(string a, string b) => a.Equals(b, StringComparison.CurrentCultureIgnoreCase);

    Task Rename(TagGroup group) => Rename(group.Name, isGroup: true,
        taken: name => _groups.Any(g => g.Id != group.Id && SameName(g.Name, name)),
        save: name => TagGroups.Save(group.Id, name),
        isActive: () => State.Tag.GroupId == group.Id);

    Task Rename(ATag tag) => Rename(tag.Name, isGroup: false,
        taken: name => _tags.Any(t => t.Id != tag.Id && SameName(t.Name, name)),
        save: name => ATag.Rename(tag.Id, name),
        isActive: () => State.Tag.Id == tag.Id);

    /// <summary>Shared rename flow; <paramref name="isGroup"/> only selects the wording.</summary>
    async Task Rename(string current, bool isGroup, Func<string, bool> taken, Action<string> save, Func<bool> isActive)
    {
        var name = await Dialogs.Prompt(L.Get("menu.tag.rename"), current, isGroup ? L.Get("menu.tag.new_group") : L.Get("msgbox.new_tag.title"));
        if (string.IsNullOrWhiteSpace(name)) return;
        name = name.Trim();
        if (name == current) return;
        if (taken(name))
        {
            Toast.Error(L.Get(isGroup ? "menu.tag.name_exists" : "tag.name_exists"));
            return;
        }
        try
        {
            await Task.Run(() => save(name));
            AppEvents.Publish("tags-changed");
            if (isActive()) Nav.Activate();
        }
        catch { Toast.Error(L.Get("tag.name_save_failed")); }
    }

    Task Delete(TagGroup group) => Delete(group.Name, isGroup: true, () => TagGroups.Delete(group.Id));

    Task Delete(ATag tag) => Delete(tag.Name, isGroup: false, () => ATag.Delete(tag.Id));

    /// <summary>Shared delete flow; <paramref name="isGroup"/> only selects the wording.</summary>
    async Task Delete(string name, bool isGroup, Action delete)
    {
        bool ok = await Dialogs.Confirm(
            L.Get(isGroup ? "menu.tag.delete_group" : "msgbox.delete_tag.title"),
            isGroup ? L.T("menu.tag.delete_message", ("name", name)) : L.T("msgbox.delete_tag.content", ("tag", name)),
            L.Get("msgbox.delete_tag.ok"), warning: true);
        if (!ok) return;
        try
        {
            await Task.Run(delete);
            AppEvents.Publish("tags-changed");
            Nav.Activate();
        }
        catch { Toast.Error(L.Get("tag.name_save_failed")); }
    }

    async Task MoveGroup(TagGroup group, int delta)
    {
        var order = _groups.Select(g => g.Id).ToList();
        int index = order.IndexOf(group.Id);
        int target = index + delta;
        // The default group always stays first.
        int minIndex = _groups.Count > 0 && _groups[0].IsDefault ? 1 : 0;
        if (index < 0 || target < minIndex || target >= order.Count) return;
        order.RemoveAt(index);
        order.Insert(target, group.Id);
        try
        {
            await Task.Run(() => TagGroups.Reorder(order));
            AppEvents.Publish("tags-changed");
        }
        catch { Toast.Error(L.Get("tag.name_save_failed")); }
    }

    List<MenuSpec> GroupMenu(TagGroup group)
    {
        int index = _groups.IndexOf(group);
        int minIndex = _groups.Count > 0 && _groups[0].IsDefault ? 1 : 0;
        return
        [
            new(L.Get("msgbox.new_tag.title"), () => _ = NewTag(group.Id)) { Icon = "tag-add" },
            MenuSpec.Separator,
            new(L.Get("menu.tag.rename"), () => _ = Rename(group)) { Icon = "edit", Disabled = group.IsDefault },
            new(L.Get("collection.reorder"))
            {
                Icon = "order",
                Disabled = group.IsDefault,
                Children =
                [
                    new MenuSpec(L.Get("menu.album.move_up"), () => _ = MoveGroup(group, -1)) { Icon = "arrow-up", Disabled = index <= minIndex },
                    new MenuSpec(L.Get("menu.album.move_down"), () => _ = MoveGroup(group, 1)) { Icon = "arrow-down", Disabled = index >= _groups.Count - 1 },
                ],
            },
            MenuSpec.Separator,
            new(L.Get("menu.tag.delete"), () => _ = Delete(group)) { Icon = "trash", Disabled = group.IsDefault, Danger = true },
        ];
    }

    List<MenuSpec> TagMenu(ATag tag) =>
    [
        new(L.Get("menu.tag.rename"), () => _ = Rename(tag)) { Icon = "edit" },
        new(L.Get("menu.tag.move_to"))
        {
            Children = _groups.Where(g => g.Id != tag.GroupId)
                .Select(g => new MenuSpec(g.Name, () => _ = MoveTag(tag, g.Id))).ToList(),
        },
        MenuSpec.Separator,
        new(L.Get("tag.delete_tag"), () => _ = Delete(tag)) { Icon = "trash", Danger = true },
    ];

    async Task MoveTag(ATag tag, TagGroupId groupId)
    {
        try
        {
            await Task.Run(() => TagGroups.MoveTags([tag.Id], groupId));
            State.Tag.CollapsedGroupIds.Remove(groupId);
            AppEvents.Publish("tags-changed");
        }
        catch { Toast.Error(L.Get("tag.name_save_failed")); }
    }

    [RelayCommand]
    void ClearSearch() => Search = "";
}
