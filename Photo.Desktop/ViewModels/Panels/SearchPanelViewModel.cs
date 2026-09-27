using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.ViewModels.Panels;

/// <summary>Search panel (ImageSearch.vue): text / semantic search box with history.</summary>
public sealed partial class SearchPanelViewModel : PanelViewModel
{
    public ObservableCollection<SidebarNode> History { get; } = [];
    [ObservableProperty] public partial string Query { get; set; } = "";

    /// <summary>Raised when the view should focus the search box.</summary>
    public event Action? FocusRequested;

    public SearchPanelViewModel()
    {
        Nav.CountAvailable += OnCount;
        SyncFromState();
    }

    public override void Dispose()
    {
        Nav.CountAvailable -= OnCount;
        base.Dispose();
    }

    public override void OnActivated()
    {
        SyncFromState();
        FocusRequested?.Invoke();
    }

    public void Focus() => FocusRequested?.Invoke();

    static string TextOf(JsonNode? item) => item switch
    {
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        JsonObject o => (string?)o["text"] ?? "",
        _ => "",
    };

    static long CountOf(JsonNode? item) => item is JsonObject o && o["count"] is JsonValue v && v.TryGetValue<long>(out var c) ? c : 0;

    void SyncFromState()
    {
        var search = State.Search;
        if (search.SearchHistoryIndex >= 0 && search.SearchHistoryIndex < search.SearchHistory.Count)
        {
            var text = TextOf(search.SearchHistory[search.SearchHistoryIndex]);
            search.SearchText = text;
            Query = text;
        }
        else
        {
            Query = search.SearchText;
        }
        RebuildHistory();
    }

    void RebuildHistory()
    {
        History.Clear();
        var search = State.Search;
        for (int i = 0; i < search.SearchHistory.Count; i++)
        {
            int index = i;
            var item = search.SearchHistory[i];
            long count = CountOf(item);
            History.Add(new SidebarNode
            {
                Key = index.ToString(),
                Label = TextOf(item),
                Icon = "search",
                Count = count,
                IsSelected = search.SearchHistoryIndex == index,
                OnClick = _ => ClickHistory(index),
                Menu = () => [new MenuSpec(L.Get("menu.home.delete"), () => DeleteHistory(index)) { Icon = "trash", Danger = true }],
            });
        }
        OnPropertyChanged(nameof(HistoryCount));
    }

    public int HistoryCount => State.Search.SearchHistory.Count;

    [RelayCommand]
    void RunSearch()
    {
        var query = Query.Trim();
        if (query.Length == 0) return;
        var search = State.Search;
        int existing = search.SearchHistory.FindIndex(item => TextOf(item) == query);
        if (existing >= 0) search.SearchHistoryIndex = existing;
        else
        {
            search.SearchHistory.Insert(0, new JsonObject { ["text"] = query, ["count"] = null });
            search.SearchHistoryIndex = 0;
            while (search.SearchHistory.Count > Settings.Search.MaxSearchHistory) search.SearchHistory.RemoveAt(search.SearchHistory.Count - 1);
        }
        search.SearchText = query;
        RebuildHistory();
        Activate(new CountRequest("search", query));
    }

    void ClickHistory(int index)
    {
        var search = State.Search;
        if (index < 0 || index >= search.SearchHistory.Count) return;
        var text = TextOf(search.SearchHistory[index]);
        if (text.Length > 0)
        {
            search.SearchText = text;
            Query = text;
        }
        search.SearchHistoryIndex = index;
        RebuildHistory();
        Activate(new CountRequest("search", text));
    }

    void DeleteHistory(int index)
    {
        var search = State.Search;
        if (index < 0 || index >= search.SearchHistory.Count) return;
        int selected = search.SearchHistoryIndex;
        search.SearchHistory.RemoveAt(index);
        if (selected == index)
        {
            search.SearchText = "";
            Query = "";
            search.SearchHistoryIndex = -1;
            Activate();
        }
        else if (selected > index)
        {
            search.SearchHistoryIndex = selected - 1;
        }
        LibrarySession.Current.Save();
        RebuildHistory();
    }

    public override Task<IReadOnlyList<MenuSpec>> GetMenu() => Task.FromResult<IReadOnlyList<MenuSpec>>(PanelMenu);

    public List<MenuSpec> PanelMenu => [new(L.Get("menu.search.clear_history"), () => _ = ClearHistory()) { Icon = "trash" }];

    async Task ClearHistory()
    {
        bool ok = await Dialogs.Confirm(L.Get("msgbox.clear_search_history.title"), L.Get("msgbox.clear_search_history.content"),
            L.Get("msgbox.clear_search_history.ok"), warning: true);
        if (!ok) return;
        var search = State.Search;
        search.SearchText = "";
        search.SearchHistory.Clear();
        search.SearchHistoryIndex = -1;
        Query = "";
        RebuildHistory();
        Activate();
    }

    void OnCount(CountRequest request, long count)
    {
        if (request.Source != "search") return;
        var search = State.Search;
        int index = search.SearchHistory.FindIndex(item => TextOf(item) == request.Key);
        if (index < 0) return;
        search.SearchHistory[index] = new JsonObject { ["text"] = request.Key, ["count"] = count };
        LibrarySession.Current.Save();
        if (index < History.Count) History[index].Count = count;
    }

    [RelayCommand]
    void ClearQuery() => Query = "";
}
