using System.Text.Json.Nodes;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.ViewModels;

/// <summary>Toolbar state and handlers (Content.vue title bar: filter / sort / group dropdowns, layout buttons).</summary>
public sealed partial class ContentViewModel
{
    bool IsCollectionPane => Session.ActivePane == "collection";

    public bool IsSmartAlbumView => !IsCollectionPane && Settings.Main.SidebarIndex == Sidebar.SmartAlbum;

    bool IsAiSearchMode => Settings.Main.SidebarIndex == Sidebar.Search;

    bool IsSimilaritySortedResultView => TempViewMode == "similar" || (!IsCollectionPane && IsAiSearchMode);

    public bool IsFixedAiResultView => TempViewMode == "person" || IsSimilaritySortedResultView;

    bool IsGroupingControlAvailable => !IsFilmstripView && !IsScanStreamingMode && TempViewMode == "none"
                                       && (IsCollectionPane || !IsAiSearchMode);

    public bool IsFileTypeDisabled => IsFixedAiResultView || TempViewMode == "album" || IsScanStreamingMode;
    public bool IsSortDisabled => IsFixedAiResultView || TempViewMode == "album" || IsScanStreamingMode;
    public bool IsGroupDisabled => IsFixedAiResultView || IsRandomSort || !IsGroupingControlAvailable;
    public bool IsSelectModeDisabled => IsScanStreamingMode || IsMapView;

    // ---- File type ----------------------------------------------------------------------

    int SmartAlbumFileTypeMask => ActiveSmartAlbum?.Query.Rules
        .Where(r => r.Field == "file_type" && r.Operator == "is")
        .Aggregate(0, (mask, r) => mask | (int)(r.Value is JsonValue v && v.TryGetValue<long>(out var l) ? l : 0)) ?? 0;

    public int ActiveFileTypeMask => IsFixedAiResultView ? 0 : IsSmartAlbumView ? SmartAlbumFileTypeMask : Settings.Search.FileType;

    public IReadOnlyList<(int Value, string Label)> FileTypeOptions
    {
        get
        {
            var labels = L.Array("toolbar.filter.file_type_options");
            string At(int i, string fallback) => labels.ElementAtOrDefault(i) is { Length: > 0 } s ? s : fallback;
            return [(0, At(0, "All")), (FileTypeImage, At(1, "Image")), (FileTypeRaw, At(2, "RAW")), (FileTypeVideo, At(3, "Video"))];
        }
    }

    public string FileTypeSummary
    {
        get
        {
            var options = FileTypeOptions;
            int mask = NormalizeFileTypeMask(ActiveFileTypeMask);
            if (mask == 0) return options[0].Label;
            var labels = new[] { FileTypeImage, FileTypeRaw, FileTypeVideo }.Where(v => (mask & v) == v)
                .Select(v => options.First(o => o.Value == v).Label).ToList();
            return labels.Count > 0 ? string.Join(" + ", labels) : options[0].Label;
        }
    }

    /// <summary>Toggle one file type in the filter (0 = all).</summary>
    public void ToggleFileType(int value)
    {
        if (IsScanStreamingMode) return;
        int current = NormalizeFileTypeMask(ActiveFileTypeMask);
        int mask = value == 0 ? 0 : current ^ value;
        mask = NormalizeFileTypeMask(mask);
        if (mask == current) return;
        if (IsSmartAlbumView)
        {
            if (ActiveSmartAlbum is not { } album) return;
            album.Query.Rules.RemoveAll(r => r.Field == "file_type");
            if (mask != 0)
                album.Query.Rules.Add(new SmartAlbumRuleState { Id = Guid.NewGuid().ToString(), Field = "file_type", Operator = "is", Value = JsonValue.Create(mask) });
            album.Count = null;
            Session.Save();
            AppEvents.Publish("smart-albums-changed");
            ScheduleUpdate(true, preserveIndex: true);
        }
        else
        {
            Settings.Search.FileType = mask;
        }
        RaiseToolbar();
    }

    public List<MenuSpec> FileTypeMenu()
    {
        int mask = NormalizeFileTypeMask(ActiveFileTypeMask);
        var options = FileTypeOptions;
        var items = new List<MenuSpec>();
        for (int i = 0; i < options.Count; i++)
        {
            var (value, label) = options[i];
            bool isChecked = value == 0 ? mask == 0 : (mask & value) == value;
            items.Add(new MenuSpec(label, () => ToggleFileType(value)) { Checked = isChecked });
            if (i == 0) items.Add(MenuSpec.Separator);
        }
        return items;
    }

    // ---- Sort ---------------------------------------------------------------------------

    public int ToolbarSortType => IsSimilaritySortedResultView ? 0 : IsSmartAlbumView ? (int)(ActiveSmartAlbum?.Sort.Type ?? 0) : Settings.Search.SortType;
    public int ToolbarSortOrder => IsSmartAlbumView ? (int)(ActiveSmartAlbum?.Sort.Order ?? 1) : Settings.Search.SortOrder;

    public string SortIcon => IsRandomSort ? "sort-shuffle" : ToolbarSortOrder == 0 ? "sorting-asc" : "sorting-desc";

    public bool IsSmartAlbumSortOverride => IsSmartAlbumView && ActiveSmartAlbum?.Sort is { } s
                                            && (s.Type != Settings.Search.SortType || s.Order != Settings.Search.SortOrder);

    public bool IsSmartAlbumGroupOverride => IsSmartAlbumView && !IsRandomSort && ActiveSmartAlbum?.Group is { } g && g.Type != Settings.Search.GroupBy;

    public void SetSort(int type, int order)
    {
        if (IsScanStreamingMode) return;
        if (IsSmartAlbumView)
        {
            if (ActiveSmartAlbum is not { } album) return;
            album.Sort.Type = type;
            album.Sort.Order = order;
            Session.Save();
            ScheduleUpdate(true, preserveIndex: true);
        }
        else
        {
            Settings.Search.SortType = type;
            Settings.Search.SortOrder = order;
        }
        RaiseToolbar();
    }

    public List<MenuSpec> SortMenu()
    {
        if (IsSimilaritySortedResultView)
            return [new MenuSpec(L.Has("toolbar.filter.similarity") ? L.Get("toolbar.filter.similarity") : "Similarity") { Checked = true }];
        var types = L.Array("toolbar.filter.sort_type_options");
        var orders = L.Array("toolbar.filter.sort_order_options");
        int type = ToolbarSortType, order = ToolbarSortOrder;
        var items = new List<MenuSpec>();
        for (int i = 0; i < types.Count; i++)
        {
            int t = i;
            items.Add(new MenuSpec(types[i], () => SetSort(t, order)) { Checked = t == type });
        }
        items.Add(MenuSpec.Separator);
        for (int i = 0; i < orders.Count; i++)
        {
            int o = i;
            items.Add(new MenuSpec(orders[i], () => SetSort(type, o)) { Checked = o == order, Disabled = IsRandomSort });
        }
        return items;
    }

    // ---- Group --------------------------------------------------------------------------

    static readonly int[] GroupValues =
    [
        GroupBy.None, GroupBy.Folder, GroupBy.FileType, GroupBy.Day, GroupBy.Month, GroupBy.Year,
        GroupBy.Rating, GroupBy.Culling, GroupBy.Location, GroupBy.Camera, GroupBy.Lens,
    ];

    public void SetGroup(int groupBy)
    {
        if (IsScanStreamingMode) return;
        if (IsSmartAlbumView)
        {
            if (ActiveSmartAlbum is not { } album) return;
            album.Group.Type = groupBy;
            Session.Save();
            ScheduleUpdate(true, preserveIndex: true);
        }
        else
        {
            Settings.Search.GroupBy = groupBy;
        }
        RaiseToolbar();
    }

    public List<MenuSpec> GroupMenu()
    {
        var labels = L.Array("toolbar.filter.group_type_options");
        if (IsFixedAiResultView)
        {
            bool none = TempViewMode is "similar" or "person";
            string label = none ? labels.ElementAtOrDefault(GroupBy.None) ?? "None" : L.Has("search.matches") ? L.Get("search.matches") : "Matches";
            return [new MenuSpec(label) { Checked = true }];
        }
        int current = EffectiveGroupBy;
        var items = new List<MenuSpec>();
        foreach (var value in GroupValues)
        {
            var label = labels.ElementAtOrDefault(value);
            if (string.IsNullOrEmpty(label)) continue;
            int v = value;
            items.Add(new MenuSpec(label, () => SetGroup(v)) { Checked = v == current });
            if (v == GroupBy.None) items.Add(MenuSpec.Separator);
        }
        return items;
    }

    // ---- Layout -------------------------------------------------------------------------

    /// <summary>Slider position 0–100.</summary>
    public double GridSizePosition
    {
        get => Math.Round(Math.Clamp(Settings.Settings.Grid.SizePosition, 0, 1) * 100);
        set
        {
            Settings.Settings.Grid.SizePosition = Math.Clamp(value / 100, 0, 1);
            OnPropertyChanged();
            OnPropertyChanged(nameof(GridSize));
        }
    }

    public string GridStyleIcon => Settings.Settings.Grid.Style switch { 0 => "layout-card", 1 => "layout-tile", _ => "layout-justified" };
    public double GridStyleIconRotation => Settings.Settings.Grid.Style == 3 ? 90 : 0;
    public string GridStyleTooltip => L.Array("settings.grid.style_options").ElementAtOrDefault(Settings.Settings.Grid.Style) ?? "";
    public double FilmstripIconRotation => Settings.Settings.Grid.PreviewPosition switch { 0 => 180, 2 => 90, 3 => 270, _ => 0 };
    public bool IsFilmstripVertical => Settings.Settings.Grid.PreviewPosition is 2 or 3;

    public void CycleGridStyle()
    {
        QuickViewVisible = false;
        if (Settings.Settings.Grid.ViewMode != "grid")
        {
            Settings.Settings.Grid.ViewMode = "grid";
            return;
        }
        Settings.Settings.Grid.Style = (Settings.Settings.Grid.Style + 1) % 4;
    }

    public void ToggleFilmstripView()
    {
        QuickViewVisible = false;
        if (IsFilmstripView) return;
        Settings.Settings.Grid.ViewMode = "filmstrip";
        FilmstripZoomFit = true;
    }

    public async Task ToggleMapView()
    {
        if (QuickViewVisible)
        {
            CloseQuickView();
            return;
        }
        if (TempViewMode == "map")
        {
            await ExitTempView();
            return;
        }
        if (IsMapView) return;
        if (SelectMode) SetSelectMode(false);
        Settings.Settings.Grid.ViewMode = "map";
    }

    /// <summary>Refresh the toolbar bindings (after view, settings or smart album changes).</summary>
    public void RaiseToolbar()
    {
        foreach (var name in (string[])
                 [
                     nameof(IsSmartAlbumView), nameof(IsFixedAiResultView), nameof(IsFileTypeDisabled), nameof(IsSortDisabled),
                     nameof(IsGroupDisabled), nameof(IsSelectModeDisabled), nameof(ActiveFileTypeMask), nameof(FileTypeSummary),
                     nameof(ToolbarSortType), nameof(ToolbarSortOrder), nameof(SortIcon), nameof(IsSmartAlbumSortOverride),
                     nameof(IsSmartAlbumGroupOverride), nameof(GridSizePosition), nameof(GridStyleIcon), nameof(GridStyleIconRotation),
                     nameof(GridStyleTooltip), nameof(FilmstripIconRotation), nameof(IsFilmstripVertical), nameof(IsFilmstripView),
                     nameof(IsMapView), nameof(IsGridView), nameof(IsInfoPanelOpen), nameof(IsDedupPanelOpen), nameof(IsRandomSort),
                     nameof(HasFileTypeFilter), nameof(IsTempView),
                 ])
            OnPropertyChanged(name);
    }

    public bool HasFileTypeFilter => ActiveFileTypeMask != 0;
    public bool IsTempView => TempViewMode != "none";

    partial void OnTempViewModeChanged(string value) => RaiseToolbar();
}
