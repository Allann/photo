using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.ViewModels.Panels;

/// <summary>Base for the left sidebar panels.</summary>
public abstract partial class PanelViewModel : ObservableObject, IDisposable, Controls.IMenuProvider
{
    /// <summary>The panel header "more" menu.</summary>
    public virtual Task<IReadOnlyList<Controls.MenuSpec>> GetMenu() => Task.FromResult<IReadOnlyList<Controls.MenuSpec>>([]);

    protected readonly List<IDisposable> Subscriptions = [];
    protected static Loc L => Loc.Instance;
    protected static UiSettings Settings => UiSettings.Instance;
    protected static LibraryState State => LibrarySession.Current.State;

    [ObservableProperty] public partial bool IsLoading { get; set; }

    /// <summary>The panel became visible (refresh counts etc.).</summary>
    public virtual void OnActivated() { }

    protected void On(string name, Action<object?> handler) => Subscriptions.Add(AppEvents.On(name, handler));

    public virtual void Dispose()
    {
        foreach (var s in Subscriptions) s.Dispose();
        Subscriptions.Clear();
    }

    /// <summary>Selecting a sidebar item makes the main pane active and refreshes the content.</summary>
    protected static void Activate(CountRequest? count = null)
    {
        LibrarySession.Current.ActivePane = "main";
        Nav.Activate(count);
    }
}

/// <summary>A row in a simple sidebar tree (library items, calendar, locations, cameras).</summary>
public sealed partial class SidebarNode : ObservableObject, Controls.IMenuProvider
{
    public string Key { get; init; } = "";
    [ObservableProperty] public partial string Label { get; set; } = "";
    [ObservableProperty] public partial string? Icon { get; set; }
    [ObservableProperty] public partial long Count { get; set; }
    [ObservableProperty] public partial string? CountText { get; set; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
    [ObservableProperty] public partial bool IsExpanded { get; set; }
    /// <summary>0 = top level; nested rows are indented and compact.</summary>
    public int Level { get; init; }
    public bool HasChildren => Children.Count > 0 || Expandable;
    public bool Expandable { get; init; }
    /// <summary>Number of filled stars for rating rows (0 = none).</summary>
    public int Stars { get; init; }
    public ObservableCollection<SidebarNode> Children { get; } = [];
    public Action<SidebarNode>? OnClick { get; init; }
    public object? Tag { get; init; }
    /// <summary>Row context menu ("more" button / right click); null for rows without one.</summary>
    public Func<IReadOnlyList<Controls.MenuSpec>>? Menu { get; init; }
    public bool HasMenu => Menu is not null;
    /// <summary>A small marker (e.g. the active tag inside a collapsed group).</summary>
    [ObservableProperty] public partial bool ShowDot { get; set; }

    public double Indent => Level * 16;
    public bool IsCompact => Level > 0;
    public bool ShowCount => Count > 0 || !string.IsNullOrEmpty(CountText);
    public string DisplayCount => CountText ?? Fmt.Number(Count);

    partial void OnCountChanged(long value)
    {
        OnPropertyChanged(nameof(ShowCount));
        OnPropertyChanged(nameof(DisplayCount));
    }

    partial void OnCountTextChanged(string? value)
    {
        OnPropertyChanged(nameof(ShowCount));
        OnPropertyChanged(nameof(DisplayCount));
    }

    /// <summary>Five slots for rating rows (true = filled star).</summary>
    public bool[] StarSlots => Stars > 0 ? Enumerable.Range(0, 5).Select(i => i < Stars).ToArray() : [];
    public bool HasStars => Stars > 0;
    public bool HasIcon => !string.IsNullOrEmpty(Icon);

    partial void OnIconChanged(string? value) => OnPropertyChanged(nameof(HasIcon));

    /// <summary>Rows without their own action (section headers) toggle their children.</summary>
    [RelayCommand]
    void Click()
    {
        if (OnClick is null && HasChildren) IsExpanded = !IsExpanded;
        else OnClick?.Invoke(this);
    }

    [RelayCommand]
    void ToggleExpand() => IsExpanded = !IsExpanded;

    public Task<IReadOnlyList<Controls.MenuSpec>> GetMenu() => Task.FromResult(Menu?.Invoke() ?? []);
}

/// <summary>Flattens a two/three-level node tree into the visible rows (expanded parents show children).</summary>
public static class NodeList
{
    public static void Rebuild(ObservableCollection<SidebarNode> target, IEnumerable<SidebarNode> roots)
    {
        var rows = new List<SidebarNode>();
        void Add(SidebarNode node)
        {
            rows.Add(node);
            if (node.IsExpanded) foreach (var child in node.Children) Add(child);
        }
        foreach (var root in roots) Add(root);
        if (rows.SequenceEqual(target)) return;
        target.Clear();
        foreach (var row in rows) target.Add(row);
    }
}
