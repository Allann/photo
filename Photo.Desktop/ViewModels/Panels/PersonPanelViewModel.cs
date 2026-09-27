using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.ViewModels.Panels;

public sealed partial class PersonItem : ObservableObject, IMenuProvider
{
    public required PersonId Id { get; init; }
    [ObservableProperty] public partial string? Name { get; set; }
    public long Count { get; init; }
    public Bitmap? Thumbnail { get; init; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
    public string DisplayName => string.IsNullOrEmpty(Name) ? Loc.Instance.Get("menu.person.unnamed") : Name;
    public string CountText => Fmt.Number(Count);
    public bool HasCount => Count > 0;
    public Action<PersonItem>? OnClick { get; init; }
    public Func<IReadOnlyList<MenuSpec>>? Menu { get; init; }

    partial void OnNameChanged(string? value) => OnPropertyChanged(nameof(DisplayName));

    [RelayCommand]
    void Click() => OnClick?.Invoke(this);

    public Task<IReadOnlyList<MenuSpec>> GetMenu() => Task.FromResult(Menu?.Invoke() ?? []);
}

/// <summary>People panel (Person.vue): face clusters with indexing controls.</summary>
public sealed partial class PersonPanelViewModel : PanelViewModel
{
    const int PageSize = 100;
    int _request;
    DispatcherTimer? _searchTimer;

    public ObservableCollection<PersonItem> Persons { get; } = [];
    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty] public partial long PersonCount { get; set; }
    [ObservableProperty] public partial bool HasMore { get; set; }
    [ObservableProperty] public partial bool IsIndexing { get; set; }
    [ObservableProperty] public partial long IncompleteCount { get; set; }
    [ObservableProperty] public partial string IndexText { get; set; } = "";
    [ObservableProperty] public partial string IndexDetail { get; set; } = "";

    public bool IsEmpty => Persons.Count == 0 && !IsLoading;
    public bool ShowResumeBanner => Persons.Count > 0 && IncompleteCount > 0 && !IsIndexing;
    public bool ShowResumeEmpty => Persons.Count == 0 && !IsLoading && !IsIndexing && IncompleteCount > 0 && Search.Length == 0;
    public string IncompleteText => L.T("face_index.incomplete", ("count", Fmt.Number(IncompleteCount)));

    public PersonPanelViewModel()
    {
        On("face_index_progress", payload =>
        {
            IsIndexing = true;
            if (payload is Dictionary<string, object?> p) UpdateProgress(
                Convert.ToInt64(p.GetValueOrDefault("current") ?? 0L), Convert.ToInt64(p.GetValueOrDefault("total") ?? 0L),
                Convert.ToInt64(p.GetValueOrDefault("faces_found") ?? 0L), p.GetValueOrDefault("phase") as string ?? "indexing");
        });
        On("cluster_progress", payload =>
        {
            if (payload is not Dictionary<string, object?> p) return;
            var phase = p.GetValueOrDefault("phase") as string ?? "";
            long current = Convert.ToInt64(p.GetValueOrDefault("current") ?? 0L), total = Convert.ToInt64(p.GetValueOrDefault("total") ?? 0L);
            IndexDetail = phase switch
            {
                "graph" => L.T("face_index.cluster_graph", ("percent", current)),
                "iterate" => L.T("face_index.cluster_iterate", ("current", current), ("total", total)),
                "converged" => L.T("face_index.cluster_converged", ("current", current)),
                "assign" => L.T("face_index.cluster_assign", ("current", current), ("total", total)),
                "thumbnail" => L.Get("face_index.cluster_thumbnail"),
                _ => "",
            };
        });
        On("face_index_finished", _ =>
        {
            IsIndexing = false;
            IndexDetail = "";
            _ = Load();
            _ = CheckStats();
        });
        Settings.Settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GeneralSettings.CategorySort)) _ = Load();
        };
        if (FaceService.CurrentProgress() is { } progress)
        {
            IsIndexing = true;
            UpdateProgress(progress.Current, progress.Total, progress.FacesFound, progress.Phase);
        }
    }

    void UpdateProgress(long current, long total, long faces, string phase)
    {
        IndexText = phase == "clustering"
            ? L.Get("face_index.clustering")
            : L.T("face_index.indexing", ("current", Fmt.Number(current)), ("total", Fmt.Number(total)));
        if (phase != "clustering") IndexDetail = faces > 0 ? L.T("face_index.faces_found", ("count", Fmt.Number(faces))) : "";
    }

    partial void OnIsIndexingChanged(bool value) => RaiseDerived();

    void RaiseDerived()
    {
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(ShowResumeBanner));
        OnPropertyChanged(nameof(ShowResumeEmpty));
        OnPropertyChanged(nameof(IncompleteText));
    }

    partial void OnSearchChanged(string value)
    {
        _searchTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) =>
        {
            _searchTimer!.Stop();
            _ = Load();
        });
        _searchTimer.Stop();
        _searchTimer.Start();
    }

    public override void OnActivated()
    {
        _ = Load(validateSelected: true);
        _ = CheckStats();
    }

    async Task CheckStats()
    {
        var stats = await Task.Run(() => { try { return Face.GetStatsFull(); } catch { return default; } });
        IncompleteCount = stats.Unprocessed;
        RaiseDerived();
    }

    public async Task Load(bool reset = true, bool validateSelected = false)
    {
        if (!reset && (!HasMore || IsLoading)) return;
        int request = reset ? ++_request : _request;
        IsLoading = true;
        var search = Search.Trim();
        long offset = reset ? 0 : Persons.Count;
        var req = new PersonPageRequest
        {
            Sort = Settings.Settings.CategorySort,
            Offset = offset,
            Limit = PageSize,
            Search = search,
            RefreshSummary = validateSelected ? new PersonPageRefreshSummary { SelectedPersonId = State.Person.Id } : null,
        };
        var page = await Task.Run(() => { try { return Person.GetPage(req); } catch { return null; } });
        if (request != _request) return;
        IsLoading = false;
        if (page is null)
        {
            RaiseDerived();
            return;
        }
        if (reset) Persons.Clear();
        bool selectedFiltered = validateSelected && page.SelectedPersonVisible == false;
        if (selectedFiltered)
        {
            State.Person.Id = null;
            State.Person.Name = null;
        }
        foreach (var person in page.Persons) Persons.Add(MakeItem(person));
        HasMore = page.HasMore;
        if (page.VisibleTotal is { } visible) PersonCount = visible;
        else if (search.Length == 0) PersonCount = page.Total;
        if (Persons.Count > 0 && !selectedFiltered && Persons.All(p => !p.IsSelected))
        {
            var match = Persons.FirstOrDefault(p => p.Id == State.Person.Id);
            Select(match ?? Persons[0], activate: match is null);
        }
        RaiseDerived();
    }

    PersonItem MakeItem(Person person)
    {
        Bitmap? bitmap = null;
        if (!string.IsNullOrEmpty(person.Thumbnail))
        {
            try
            {
                using var ms = new MemoryStream(Convert.FromBase64String(person.Thumbnail));
                bitmap = new Bitmap(ms);
            }
            catch { }
        }
        PersonItem? item = null;
        item = new PersonItem
        {
            Id = person.Id,
            Name = person.Name,
            Count = person.Count ?? 0,
            Thumbnail = bitmap,
            IsSelected = person.Id == State.Person.Id,
            OnClick = p => Select(p, true),
            Menu = () => ItemMenu(item!),
        };
        return item;
    }

    public void LoadMore() => _ = Load(reset: false);

    void Select(PersonItem person, bool activate)
    {
        foreach (var p in Persons) p.IsSelected = p == person;
        State.Person.Id = person.Id;
        State.Person.Name = person.Name;
        if (activate) Activate();
        else LibrarySession.Current.Save();
    }

    List<MenuSpec> ItemMenu(PersonItem person) =>
    [
        new(L.Get("menu.person.rename"), () => _ = Rename(person)) { Icon = "rename" },
        MenuSpec.Separator,
        new(L.Get("menu.person.delete"), () => _ = Delete(person)) { Icon = "trash", Danger = true },
    ];

    public override Task<IReadOnlyList<MenuSpec>> GetMenu() => Task.FromResult<IReadOnlyList<MenuSpec>>(PanelMenu);

    public List<MenuSpec> PanelMenu =>
    [
        new(L.Get("menu.person.index_faces"), () => _ = IndexFaces()) { Icon = "update", Disabled = IsIndexing },
        MenuSpec.Separator,
        new(L.Get("menu.person.reset_index"), () => _ = ResetFaces()) { Icon = "trash", Disabled = IsIndexing },
    ];

    async Task Rename(PersonItem person)
    {
        var name = await Dialogs.Prompt(L.Get("menu.person.rename"), person.Name ?? "", L.Get("menu.person.unnamed"));
        if (name is null || name.Trim().Length == 0 || name.Trim() == person.Name) return;
        try
        {
            await Task.Run(() => Person.Rename(person.Id, name.Trim()));
            person.Name = name.Trim();
            if (State.Person.Id == person.Id)
            {
                State.Person.Name = person.Name;
                Nav.Activate();
            }
        }
        catch (Exception e) { Log.Error($"Rename person failed: {e.Message}"); }
    }

    async Task Delete(PersonItem person)
    {
        bool ok = await Dialogs.Confirm(L.Get("msgbox.delete_person.title"), L.T("msgbox.delete_person.content", ("person", person.DisplayName)),
            L.Get("msgbox.delete_person.ok"), warning: true);
        if (!ok) return;
        try { await Task.Run(() => Person.Delete(person.Id)); }
        catch { return; }
        int index = Persons.IndexOf(person);
        Persons.Remove(person);
        PersonCount = Math.Max(0, PersonCount - 1);
        if (Persons.Count > 0) Select(Persons[Math.Max(0, index - 1)], true);
        else
        {
            State.Person.Id = null;
            Activate();
        }
        RaiseDerived();
    }

    [RelayCommand]
    public async Task IndexFaces()
    {
        if (IsIndexing) return;
        IsIndexing = true;
        var index = Math.Clamp(Settings.Settings.Face.ClusterThresholdIndex, 0, UiSettings.FaceClusterThresholds.Length - 1);
        try { await Task.Run(() => FaceService.StartIndexing(UiSettings.FaceClusterThresholds[index])); }
        catch (Exception e)
        {
            Log.Error($"Index faces failed: {e.Message}");
            IsIndexing = false;
        }
    }

    [RelayCommand]
    void CancelIndex() => FaceService.Cancel();

    async Task ResetFaces()
    {
        bool ok = await Dialogs.Confirm(L.Get("msgbox.reset_faces.title"), L.Get("msgbox.reset_faces.content"), L.Get("msgbox.reset_faces.ok"), warning: true);
        if (!ok) return;
        State.Person.Id = null;
        State.Person.Name = null;
        try { await Task.Run(FaceService.Reset); } catch { }
        Search = "";
        PersonCount = 0;
        await Load();
        await CheckStats();
        Activate();
    }

    [RelayCommand]
    void ClearSearch() => Search = "";
}
