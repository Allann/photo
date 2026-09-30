using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Photo.Desktop.Community;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.ViewModels.Panels;

/// <summary>Collections tray at the bottom of the left pane (CollectionTray.vue).</summary>
public sealed partial class CollectionTrayViewModel : PanelViewModel
{
    List<ACollection> _all = [];
    Dictionary<CollectionId, long> _counts = new();
    int _request;

    public ObservableCollection<SidebarNode> Items { get; } = [];
    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty] public partial bool IsDragTarget { get; set; }
    public int Total => _all.Count;
    public bool ShowSearch => _all.Count > 10;
    public bool IsEmpty => !IsLoading && _all.Count == 0;
    public bool NoMatches => _all.Count > 0 && Items.Count == 0;
    public bool CanAdd => _all.Count < Math.Max(1, Settings.Main.MaxCollectionCount);
    public string Header => _all.Count > 0 ? $"{L.Get("collection.title")} ({Fmt.Number(_all.Count)})" : L.Get("collection.title");
    public bool Expanded => Settings.CollectionTray.Expanded;
    public bool IsActive => LibrarySession.Current.ActivePane == "collection";

    public CollectionTrayViewModel()
    {
        On("collections-changed", _ => _ = Load());
        On(ShareQueue.ChangedEvent, _ => _ = Load());
        On("library-switched", _ => _ = Load());
        On("content-items-drag-state", payload => IsDragTarget = payload is true);
        Nav.ContentChanged += _ => OnPropertyChanged(nameof(IsActive));
        Settings.CollectionTray.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CollectionTraySettings.Expanded)) OnPropertyChanged(nameof(Expanded));
        };
        _ = Load();
    }

    public void Reload() => _ = Load();

    partial void OnSearchChanged(string value) => Rebuild();

    public async Task Load(CollectionId? preferredId = null)
    {
        int request = ++_request;
        IsLoading = true;
        var (list, counts) = await Task.Run(() =>
        {
            try { return (ACollection.List(), ACollection.GetCounts()); }
            catch { return (new List<ACollection>(), new Dictionary<CollectionId, long>()); }
        });
        if (request != _request) return;
        _all = list;
        _counts = counts;
        var selected = preferredId ?? State.Collection.SelectedId;
        State.Collection.SelectedId = _all.Any(c => c.Id == selected) ? selected : null;
        IsLoading = false;
        Rebuild();
    }

    void Rebuild()
    {
        var query = Search.Trim().ToLowerInvariant();
        ClearSearchWhenHidden();
        Items.Clear();
        foreach (var collection in _all.Where(c => Matches(c, query)))
            Items.Add(NodeFor(collection));
        OnPropertyChanged(nameof(Total));
        OnPropertyChanged(nameof(ShowSearch));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(NoMatches));
        OnPropertyChanged(nameof(CanAdd));
        OnPropertyChanged(nameof(Header));
        OnPropertyChanged(nameof(IsActive));
    }

    /// <summary>The search box only shows with more than ten collections; a hidden box keeps no filter.</summary>
    void ClearSearchWhenHidden()
    {
        if (!ShowSearch && Search.Length > 0) Search = "";
    }

    static bool Matches(ACollection c, string query) => query.Length == 0 || c.Name.ToLowerInvariant().Contains(query);

    SidebarNode NodeFor(ACollection c) => new()
    {
        Key = c.Id.ToString(),
        Label = LabelOf(c),
        Icon = IconOf(c),
        Count = _counts.GetValueOrDefault(c.Id),
        IsSelected = State.Collection.SelectedId == c.Id,
        Tag = c,
        OnClick = _ => Select(c),
        Menu = () => Menu(c),
    };

    /// <summary>The Community Collection shows the localised "Community" and a cloud; others their own name and a bookmark.</summary>
    static string LabelOf(ACollection c) => c.IsProtected ? L.Get("community.title") : c.Name;

    static string IconOf(ACollection c) => c.IsProtected ? "cloud" : "bookmark";

    void Select(ACollection collection)
    {
        LibrarySession.Current.ActivePane = "collection";
        State.Collection.SelectedId = collection.Id;
        foreach (var item in Items) item.IsSelected = item.Key == collection.Id.ToString();
        Nav.Activate(new CountRequest("collection", collection.Id.ToString()));
        OnPropertyChanged(nameof(IsActive));
    }

    [RelayCommand]
    void ToggleExpanded() => Settings.CollectionTray.Expanded = !Settings.CollectionTray.Expanded;

    [RelayCommand]
    async Task Add()
    {
        if (!CanAdd) return;
        var name = await Dialogs.Prompt(L.Get("collection.add"), L.T("collection.default_name", ("index", _all.Count + 1)),
            L.Get("collection.enter_new_collection_name"));
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            var created = await Task.Run(() => ACollection.Create(name.Trim()));
            await Load(created.Id);
            if (_all.FirstOrDefault(c => c.Id == created.Id) is { } c) Select(c);
        }
        catch (Exception e)
        {
            Toast.Error(e.Message.Contains("already exists") ? L.Get("collection.name_exists") : L.Get("collection.name_save_failed"));
        }
    }

    List<MenuSpec> Menu(ACollection collection)
    {
        if (collection.IsProtected)
        {
            // Protected: no rename, delete, clear or reorder. Only what Community sharing allows.
            var failed = ShareQueue.Statuses.Values.Count(s => s.Status == ShareStatus.Failed);
            return
            [
                new(L.Get("community.retry_failed"), () => _ = RetryFailed()) { Icon = "refresh", Disabled = failed == 0 },
            ];
        }
        int index = _all.IndexOf(collection);
        return
        [
            new(L.Get("collection.rename"), () => _ = Rename(collection)) { Icon = "edit" },
            new(L.Get("collection.reorder"))
            {
                Icon = "order",
                Children =
                [
                    new MenuSpec(L.Get("menu.album.move_up"), () => _ = Move(collection, -1)) { Icon = "arrow-up", Disabled = index <= 0 },
                    new MenuSpec(L.Get("menu.album.move_down"), () => _ = Move(collection, 1)) { Icon = "arrow-down", Disabled = index >= _all.Count - 1 },
                ],
            },
            new(L.Get("collection.clear"), () => _ = Clear(collection)),
            MenuSpec.Separator,
            new(L.Get("community.share_series"), () => _ = ShareAsSeries(collection)) { Icon = "cloud", Disabled = collection.Count == 0 },
            MenuSpec.Separator,
            new(L.Get("collection.delete"), () => _ = Delete(collection)) { Icon = "trash", Danger = true },
        ];
    }

    async Task Rename(ACollection collection)
    {
        var name = await Dialogs.Prompt(L.Get("collection.rename"), collection.Name, L.Get("collection.enter_new_collection_name"));
        if (string.IsNullOrWhiteSpace(name) || name.Trim() == collection.Name) return;
        try
        {
            await Task.Run(() => ACollection.Rename(collection.Id, name.Trim()));
            await Load(collection.Id);
            AppEvents.Publish("refresh-content");
        }
        catch (Exception e)
        {
            Toast.Error(e.Message.Contains("already exists") ? L.Get("collection.name_exists") : L.Get("collection.name_save_failed"));
        }
    }

    async Task Move(ACollection collection, int delta)
    {
        int index = _all.IndexOf(collection);
        int target = index + delta;
        if (index < 0 || target < 0 || target >= _all.Count) return;
        _all.RemoveAt(index);
        _all.Insert(target, collection);
        var order = _all.Select((c, i) => new ACollectionOrder { Id = c.Id, SortOrder = i }).ToList();
        try { await Task.Run(() => ACollection.Reorder(order)); }
        catch (Exception e) { Log.Error($"Failed to reorder collections: {e.Message}"); }
        await Load();
    }

    async Task Clear(ACollection collection)
    {
        bool ok = await Dialogs.Confirm(L.Get("collection.clear_confirm_title"), L.T("collection.clear_confirm_message", ("name", collection.Name)),
            L.Get("collection.clear_confirm_ok"));
        if (!ok) return;
        try { await Task.Run(() => ACollection.Clear(collection.Id)); } catch { }
        await Load();
        AppEvents.Publish("refresh-content");
    }

    async Task Delete(ACollection collection)
    {
        bool ok = await Dialogs.Confirm(L.Get("collection.delete_confirm_title"), L.T("collection.delete_confirm_message", ("name", collection.Name)),
            L.Get("collection.delete_confirm_ok"), warning: true);
        if (!ok) return;
        bool wasSelected = State.Collection.SelectedId == collection.Id;
        int index = _all.IndexOf(collection);
        var replacement = wasSelected ? (_all.ElementAtOrDefault(index + 1) ?? _all.ElementAtOrDefault(index - 1))?.Id : null;
        try { await Task.Run(() => ACollection.Delete(collection.Id)); } catch { }
        await Load(replacement);
        AppEvents.Publish("refresh-content");
        AppEvents.Publish("collection-deleted", collection.Id);
    }

    /// <summary>Paid Tier: Shares the collection's images as a Series in Community, in the collection's order (#36).</summary>
    static async Task ShareAsSeries(ACollection collection)
    {
        var ids = await Task.Run(() => ACollection.ImageFileIds(collection.Id));
        var flow = new CommunityActions(new CommunityDialogs(_ => Task.FromResult(true)), CommunitySession.Instance, AppShareQueue.Instance);
        await flow.ShareSeriesAsync(collection.Name, ids);
    }

    static async Task RetryFailed()
    {
        var count = await ShareQueue.RetryFailedAsync();
        if (count > 0) Toast.Info(L.T("community.retry_toast", ("count", count)));
    }

    /// <summary>Files were dropped on a collection row.</summary>
    public async Task AddFiles(CollectionId collectionId, IReadOnlyList<FileId> fileIds)
    {
        if (fileIds.Count == 0) return;
        try
        {
            var result = await Task.Run(() => LibraryOperations.AddFilesToCollection(collectionId, fileIds.ToList()));
            if (result.Added > 0) Toast.Success(L.T("collection.added_toast", ("count", result.Added)));
            if (result.Skipped > 0) Toast.Info(L.T("collection.already_exists_toast", ("count", result.Skipped)));
            await Load();
            AppEvents.Publish("collection-files-added", (collectionId, result.AddedFileIds));
        }
        catch
        {
            Toast.Error(L.T("collection.add_failed_toast", ("count", 1)));
        }
    }

    [RelayCommand]
    void ClearSearch() => Search = "";
}
