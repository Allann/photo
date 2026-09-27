using System.Collections.ObjectModel;
using Photo.Desktop.Services;

namespace Photo.Desktop.ViewModels.Panels;

/// <summary>Library panel (Library.vue): all files, on this day, favorites, ratings, culling, subjects.</summary>
public sealed partial class LibraryPanelViewModel : PanelViewModel
{
    public ObservableCollection<SidebarNode> Rows { get; } = [];

    readonly SidebarNode _all, _today, _fav, _ratings, _culling, _subjects;
    readonly List<SidebarNode> _roots;
    int _countRequest, _subjectCountRequest;

    public LibraryPanelViewModel()
    {
        _all = Item(LibItem.All, "library.all_files", "files");
        _today = Item(LibItem.Today, "library.on_this_day", "history");
        _fav = Item(LibItem.Favorites, "favorite.files", "heart-fill");

        _ratings = Section("rating.title", () => State.Library.RatingsExpanded, v => State.Library.RatingsExpanded = v);
        _ratings.Children.Add(Rating(Rate.All, "rating.rated", "star-filled"));
        foreach (var r in new[] { 5, 4, 3, 2, 1 }) _ratings.Children.Add(Rating(r, null, null));
        _ratings.Children.Add(Rating(Rate.Unrated, "rating.unrated", "star"));

        _culling = Section("culling.title", () => State.Library.CullingExpanded, v => State.Library.CullingExpanded = v);
        _culling.Children.Add(Culling("pick", "culling.picks", "flag-fill"));
        _culling.Children.Add(Culling("reject", "culling.rejected", "flag-off"));
        _culling.Children.Add(Culling("unreviewed", "culling.unreviewed", "flag"));

        _subjects = Section("subject.title", () => State.Library.SubjectsExpanded, v => State.Library.SubjectsExpanded = v);
        foreach (var subject in SubjectTaxonomy.Roots)
        {
            var node = Subject(subject, 1);
            foreach (var child in subject.Children) node.Children.Add(Subject(child, 2));
            _subjects.Children.Add(node);
        }
        _roots = [_all, _today, _fav, _ratings, _culling, _subjects];
        foreach (var node in _roots.Concat(_subjects.Children))
            node.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SidebarNode.IsExpanded)) Rebuild(); };
        On(SubjectIndexer.UpdatedEvent, _ => _ = RefreshSubjectCounts());
        On("library-switched", _ => SubjectIndexer.Schedule());
        UpdateSelection();
        Rebuild();
    }

    SidebarNode Item(string item, string labelKey, string icon) => new()
    {
        Key = item,
        Label = L.Get(labelKey),
        Icon = icon,
        OnClick = _ => SelectItem(item),
    };

    SidebarNode Section(string labelKey, Func<bool> get, Action<bool> set)
    {
        var node = new SidebarNode { Label = L.Get(labelKey), Expandable = true, IsExpanded = get() };
        node.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(SidebarNode.IsExpanded)) return;
            set(node.IsExpanded);
            LibrarySession.Current.Save();
        };
        return node;
    }

    SidebarNode Rating(int rating, string? labelKey, string? icon) => new()
    {
        Key = $"rating:{rating}",
        Label = labelKey is null ? "" : L.Get(labelKey),
        Icon = icon,
        Stars = rating > 0 ? rating : 0,
        Level = 1,
        Tag = rating,
        OnClick = _ => SelectRating(rating),
    };

    /// <summary>A subject category (level 1, expandable when it has sub-subjects) or sub-subject (level 2).</summary>
    SidebarNode Subject(SubjectNode subject, int level)
    {
        var node = new SidebarNode
        {
            Key = subject.Id,
            Label = L.Get($"subject.items.{subject.Id}"),
            // Sub-subjects get a bullet so their labels line up under the category's label, past its chevron.
            Icon = level == 1 ? subject.Icon : "dot",
            Level = level,
            Expandable = !subject.IsLeaf,
            IsExpanded = State.Library.ExpandedSubjects.Contains(subject.Id),
            OnClick = _ => SelectSubject(subject.Id),
        };
        if (!subject.IsLeaf)
        {
            node.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(SidebarNode.IsExpanded)) return;
                var expanded = State.Library.ExpandedSubjects;
                expanded.Remove(subject.Id);
                if (node.IsExpanded) expanded.Add(subject.Id);
                UpdateSelection();
                LibrarySession.Current.Save();
            };
        }
        return node;
    }

    SidebarNode Culling(string item, string labelKey, string icon) => new()
    {
        Key = $"culling:{item}",
        Label = L.Get(labelKey),
        Icon = icon,
        Level = 1,
        OnClick = _ => SelectCulling(item),
    };

    void Rebuild() => NodeList.Rebuild(Rows, _roots);

    void UpdateSelection()
    {
        var lib = State.Library;
        _all.IsSelected = lib.Item == LibItem.All;
        _today.IsSelected = lib.Item == LibItem.Today;
        _fav.IsSelected = lib.Item == LibItem.Favorites;
        foreach (var node in _ratings.Children) node.IsSelected = lib.Item == LibItem.Ratings && State.Rating.Item == (int)node.Tag!;
        foreach (var node in _culling.Children) node.IsSelected = lib.Item == LibItem.Culling && node.Key == $"culling:{State.Culling.Item}";
        var subject = lib.Item == LibItem.Subjects ? SubjectTaxonomy.Find(lib.SmartId)?.Id : null;
        foreach (var category in _subjects.Children)
        {
            category.IsSelected = category.Key == subject;
            bool childSelected = false;
            foreach (var node in category.Children) childSelected |= node.IsSelected = node.Key == subject;
            // Mark a collapsed category whose sub-subject is the current view.
            category.ShowDot = childSelected && !category.IsExpanded;
        }
    }

    void SelectItem(string item)
    {
        State.Library.Item = item;
        UpdateSelection();
        Activate(new CountRequest("library", item));
    }

    void SelectRating(int rating)
    {
        State.Library.Item = LibItem.Ratings;
        State.Rating.Item = rating;
        UpdateSelection();
        Activate(new CountRequest("library", $"rating:{rating}"));
    }

    void SelectCulling(string item)
    {
        State.Library.Item = LibItem.Culling;
        State.Culling.Item = item;
        UpdateSelection();
        Activate(new CountRequest("library", $"culling:{item}"));
    }

    void SelectSubject(string id)
    {
        State.Library.Item = LibItem.Subjects;
        State.Library.SmartId = id;
        UpdateSelection();
        Activate(new CountRequest("library", $"subject:{id}"));
    }

    public override void OnActivated()
    {
        UpdateSelection();
        _ = RefreshCounts();
        _ = RefreshSubjectCounts();
        // Picks up files embedded or face-scanned since the last pass (and a switched library).
        SubjectIndexer.Schedule();
    }

    async Task RefreshSubjectCounts()
    {
        int request = ++_subjectCountRequest;
        var counts = await Task.Run(() => { try { return AFile.GetSubjectCounts(); } catch { return null; } });
        if (counts is null || request != _subjectCountRequest) return;
        foreach (var category in _subjects.Children)
        {
            category.Count = counts.GetValueOrDefault(category.Key);
            foreach (var node in category.Children) node.Count = counts.GetValueOrDefault(node.Key);
        }
    }

    async Task RefreshCounts()
    {
        int request = ++_countRequest;
        LibraryVisibleCounts? counts = await Task.Run(() => { try { return AFile.GetLibraryVisibleCounts(); } catch { return null; } });
        if (counts is null || request != _countRequest) return;
        _all.Count = counts.All;
        _today.Count = counts.Today;
        _fav.Count = counts.Favorite;
        foreach (var node in _ratings.Children)
        {
            node.Count = (int)node.Tag! switch
            {
                Rate.All => counts.Rated,
                Rate.Unrated => counts.Unrated,
                5 => counts.Rating5,
                4 => counts.Rating4,
                3 => counts.Rating3,
                2 => counts.Rating2,
                1 => counts.Rating1,
                _ => 0,
            };
        }
        foreach (var node in _culling.Children)
        {
            node.Count = node.Key switch
            {
                "culling:pick" => counts.Pick,
                "culling:reject" => counts.Reject,
                _ => counts.Unreviewed,
            };
        }
    }
}
