using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.ViewModels.Panels;

/// <summary>A folder in an album's tree (AlbumFolder.vue node).</summary>
public sealed partial class FolderNode : ObservableObject, IMenuProvider
{
    public required AlbumNode Album { get; init; }
    public FolderNode? Parent { get; init; }
    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string Path { get; set; } = "";
    [ObservableProperty] public partial bool HasSubfolders { get; set; }
    [ObservableProperty] public partial bool IsExpanded { get; set; }
    [ObservableProperty] public partial bool IsFavorite { get; set; }
    [ObservableProperty] public partial bool IsExcluded { get; set; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
    [ObservableProperty] public partial bool IsMatched { get; set; }
    [ObservableProperty] public partial bool IsDimmed { get; set; }
    [ObservableProperty] public partial long FileCount { get; set; }
    public DateTimeOffset? ModifiedAt { get; set; }
    public DateTimeOffset? CreatedAt { get; set; }
    public List<FolderNode>? Children { get; set; }
    public int Depth { get; init; }
    public bool IsRoot => Parent is null;
    public bool ShowMenu => Album.ShowMenu;
    public double Indent => Depth * 16;
    public bool CanExpand => HasSubfolders && !IsExcluded;
    public string FolderIcon => IsExcluded ? "folder-off" : "folder";
    public bool HasFileCount => FileCount > 0;
    public string FileCountText => Fmt.Number(FileCount);

    partial void OnHasSubfoldersChanged(bool value) => OnPropertyChanged(nameof(CanExpand));
    partial void OnIsExcludedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanExpand));
        OnPropertyChanged(nameof(FolderIcon));
    }
    partial void OnFileCountChanged(long value)
    {
        OnPropertyChanged(nameof(HasFileCount));
        OnPropertyChanged(nameof(FileCountText));
    }

    public Action<FolderNode>? OnClick { get; set; }
    public Action<FolderNode>? OnDoubleClick { get; set; }
    public Action<FolderNode>? OnToggle { get; set; }
    public Func<FolderNode, Task<IReadOnlyList<MenuSpec>>>? Menu { get; set; }

    [RelayCommand]
    void Click() => OnClick?.Invoke(this);

    [RelayCommand]
    void Toggle() => OnToggle?.Invoke(this);

    public void DoubleClick() => OnDoubleClick?.Invoke(this);

    public Task<IReadOnlyList<MenuSpec>> GetMenu() => Menu?.Invoke(this) ?? Task.FromResult<IReadOnlyList<MenuSpec>>([]);

    public void UpdatePath(string oldPath, string newPath)
    {
        if (Path == oldPath)
        {
            Path = newPath;
            Name = Fmt.FolderName(newPath);
        }
        else if (Path.StartsWith(oldPath + Fmt.Separator, StringComparison.Ordinal))
        {
            Path = newPath + Path[oldPath.Length..];
        }
        foreach (var child in Children ?? []) child.UpdatePath(oldPath, newPath);
    }
}

/// <summary>An album row with its folder tree (AlbumList.vue album item).</summary>
public sealed partial class AlbumNode : ObservableObject, IMenuProvider
{
    public required Album Album { get; set; }
    public AlbumId Id => Album.Id ?? throw new InvalidOperationException("An album node always wraps a stored album.");
    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string? Description { get; set; }
    [ObservableProperty] public partial Bitmap? Cover { get; set; }
    [ObservableProperty] public partial bool IsExpanded { get; set; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
    /// <summary>A folder of this album is selected (album row highlighted but not "selected").</summary>
    [ObservableProperty] public partial bool ContainsSelection { get; set; }
    [ObservableProperty] public partial bool IsAccessible { get; set; } = true;
    [ObservableProperty] public partial long Count { get; set; }
    [ObservableProperty] public partial AlbumScanState ScanState { get; set; }
    [ObservableProperty] public partial bool IsPartiallyIndexed { get; set; }
    public FolderNode? Root { get; set; }
    /// <summary>Row "more" menus are shown (main sidebar tree, not a destination picker).</summary>
    public bool ShowMenu { get; init; }
    /// <summary>Visible folder rows (flattened tree).</summary>
    public ObservableCollection<FolderNode> Folders { get; } = [];
    public bool ShowFolders => IsExpanded && Folders.Count > 0 && ScanState is not (AlbumScanState.Scanning or AlbumScanState.Queued);
    public bool HasCount => Count > 0;
    public string CountText => Fmt.Number(Count);
    public bool IsScanning => ScanState == AlbumScanState.Scanning;
    public bool IsQueued => ScanState == AlbumScanState.Queued;
    public bool IsPausedOrPartial => !IsScanning && !IsQueued && (ScanState == AlbumScanState.Paused || IsPartiallyIndexed);
    public bool ShowCover => !IsScanning && !IsQueued && !IsPausedOrPartial && Cover is not null;
    public bool ShowFallbackIcon => !IsScanning && !IsQueued && !IsPausedOrPartial && Cover is null;
    public bool HasDescription => !string.IsNullOrEmpty(Description);

    partial void OnIsExpandedChanged(bool value) => OnPropertyChanged(nameof(ShowFolders));
    partial void OnCountChanged(long value)
    {
        OnPropertyChanged(nameof(HasCount));
        OnPropertyChanged(nameof(CountText));
    }
    partial void OnScanStateChanged(AlbumScanState value) => RaiseScan();
    partial void OnIsPartiallyIndexedChanged(bool value) => RaiseScan();
    partial void OnCoverChanged(Bitmap? value) => RaiseScan();
    partial void OnDescriptionChanged(string? value) => OnPropertyChanged(nameof(HasDescription));

    void RaiseScan()
    {
        OnPropertyChanged(nameof(IsScanning));
        OnPropertyChanged(nameof(IsQueued));
        OnPropertyChanged(nameof(IsPausedOrPartial));
        OnPropertyChanged(nameof(ShowCover));
        OnPropertyChanged(nameof(ShowFallbackIcon));
        OnPropertyChanged(nameof(ShowFolders));
    }

    public void RaiseFoldersChanged() => OnPropertyChanged(nameof(ShowFolders));

    public Action<AlbumNode>? OnClick { get; set; }
    public Action<AlbumNode>? OnDoubleClick { get; set; }
    public Action<AlbumNode>? OnToggle { get; set; }
    public Action<AlbumNode>? OnScanClick { get; set; }
    public Func<AlbumNode, Task<IReadOnlyList<MenuSpec>>>? Menu { get; set; }

    [RelayCommand]
    void Click() => OnClick?.Invoke(this);

    [RelayCommand]
    void Toggle() => OnToggle?.Invoke(this);

    [RelayCommand]
    void ScanClick() => OnScanClick?.Invoke(this);

    public void DoubleClick() => OnDoubleClick?.Invoke(this);

    public Task<IReadOnlyList<MenuSpec>> GetMenu() => Menu?.Invoke(this) ?? Task.FromResult<IReadOnlyList<MenuSpec>>([]);
}

public enum AlbumTreeMode { Main, Destination }

/// <summary>
/// Albums with lazily loaded folder trees. Main mode drives the content view (libConfig.album);
/// destination mode is the MoveTo picker (libConfig.destFolder).
/// </summary>
public sealed partial class AlbumTreeViewModel : ObservableObject, IDisposable
{
    static UiSettings Settings => UiSettings.Instance;
    static LibraryState State => LibrarySession.Current.State;

    readonly List<IDisposable> _subscriptions = [];
    int _folderRequest;
    List<AFolder>? _allFolders;

    public AlbumTreeMode Mode { get; }
    public bool IsMainMode => Mode == AlbumTreeMode.Main;
    public ObservableCollection<AlbumNode> Albums { get; } = [];
    public ObservableCollection<AlbumNode> VisibleAlbums { get; } = [];
    [ObservableProperty] public partial bool IsLoading { get; set; } = true;
    [ObservableProperty] public partial string FolderSearch { get; set; } = "";
    [ObservableProperty] public partial bool FavoritesOnly { get; set; }
    [ObservableProperty] public partial bool IsFolderSearchLoading { get; set; }

    /// <summary>Destination picked in destination mode.</summary>
    [ObservableProperty] public partial AlbumId? DestAlbumId { get; set; }
    [ObservableProperty] public partial string? DestFolderPath { get; set; }
    [ObservableProperty] public partial FolderId? DestFolderId { get; set; }
    [ObservableProperty] public partial bool DestAlbumSelected { get; set; }

    /// <summary>Album context menu provider (set by the panel; main mode only).</summary>
    public Func<AlbumNode, Task<IReadOnlyList<MenuSpec>>>? AlbumMenu { get; set; }
    /// <summary>Folder context menu provider (set by the panel; main mode only).</summary>
    public Func<FolderNode, Task<IReadOnlyList<MenuSpec>>>? FolderMenu { get; set; }

    public bool IsFiltering => Mode == AlbumTreeMode.Main && (FolderSearch.Trim().Length > 0 || FavoritesOnly);
    public bool IsEmpty => !IsLoading && Albums.Count == 0;
    public bool NoMatches => !IsFolderSearchLoading && VisibleAlbums.Count == 0 && Albums.Count > 0;

    public AlbumTreeViewModel(AlbumTreeMode mode)
    {
        Mode = mode;
        if (mode == AlbumTreeMode.Main)
        {
            _subscriptions.Add(AppEvents.On<AlbumCoverChanged>("album-cover-changed", e => _ = OnCoverChanged(e)));
            _subscriptions.Add(AppEvents.On("expand-album-folder", payload =>
            {
                if (payload is ValueTuple<AlbumId, string> t) _ = RevealFolder(t.Item1, t.Item2);
            }));
            _subscriptions.Add(AppEvents.On<List<FolderPathMigration>>("album-folder-paths-migrated", OnPathsMigrated));
            _subscriptions.Add(AppEvents.On<IndexProgressPayload>("index_progress", p =>
            {
                if (Find(p.AlbumId) is { } node)
                {
                    node.Album.Indexed = p.Current;
                    node.Album.Total = p.Total;
                }
            }));
            _subscriptions.Add(AppEvents.On<IndexFinishedPayload>("index_finished", p => _ = OnIndexFinished(p.AlbumId)));
            _subscriptions.Add(AppEvents.On<ViewModels.AlbumsRefreshed>("albums-refreshed", e => _ = OnAlbumsRefreshed(e)));
            IndexingService.Instance.PropertyChanged += OnIndexingChanged;
            Nav.CountAvailable += OnCountAvailable;
        }
    }

    public void Dispose()
    {
        foreach (var s in _subscriptions) s.Dispose();
        IndexingService.Instance.PropertyChanged -= OnIndexingChanged;
        Nav.CountAvailable -= OnCountAvailable;
    }

    void OnIndexingChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(IndexingService.Revision)) return;
        foreach (var album in Albums) UpdateScanState(album);
    }

    static void UpdateScanState(AlbumNode node)
    {
        node.ScanState = IndexingService.Instance.GetState(node.Id);
        node.IsPartiallyIndexed = (node.Album.Indexed ?? 0) > 0 && (node.Album.Indexed ?? 0) < (node.Album.Total ?? 0);
        node.RaiseFoldersChanged();
    }

    AlbumNode? Find(AlbumId id) => Albums.FirstOrDefault(a => a.Id == id);

    // ---------------------------------------------------------------------------------
    // Loading
    // ---------------------------------------------------------------------------------

    public async Task Load()
    {
        IsLoading = true;
        var albums = await Task.Run(() => { try { return LibraryOperations.GetAllAlbums(true); } catch { return []; } });
        Albums.Clear();
        foreach (var album in albums) Albums.Add(MakeNode(album));
        IsLoading = false;
        RebuildVisible();
        OnPropertyChanged(nameof(IsEmpty));
        foreach (var node in Albums) _ = LoadCover(node);
        if (Mode == AlbumTreeMode.Main)
        {
            _ = RefreshCounts();
            if (State.Album.Id is { } albumId) await RevealFolder(albumId, State.Album.FolderPath);
            UpdateSelection();
        }
    }

    /// <summary>Destination mode limited to one album, with its root folder preselected (import dialog).</summary>
    public async Task LoadSingle(Album album)
    {
        IsLoading = true;
        Albums.Clear();
        var node = MakeNode(album);
        Albums.Add(node);
        IsLoading = false;
        RebuildVisible();
        await ToggleAlbum(node, expand: true);
        if (node.Root is { } root)
        {
            DestAlbumId = node.Id;
            DestFolderPath = root.Path;
            DestFolderId = null;
            DestAlbumSelected = false;
            if (root.HasSubfolders && !root.IsExpanded) await ToggleFolder(root, expand: true);
        }
        UpdateSelection();
    }

    AlbumNode MakeNode(Album album)
    {
        var node = new AlbumNode
        {
            Album = album,
            Name = album.Name,
            Description = album.Description,
            IsAccessible = album.IsAccessible,
            ShowMenu = IsMainMode,
        };
        node.OnClick = n => _ = ClickAlbum(n);
        node.OnDoubleClick = n => _ = DoubleClickAlbum(n);
        node.OnToggle = n => _ = ToggleAlbum(n);
        node.OnScanClick = n => ToggleScan(n);
        node.Menu = n => AlbumMenu?.Invoke(n) ?? Task.FromResult<IReadOnlyList<MenuSpec>>([]);
        UpdateScanState(node);
        return node;
    }

    static async Task LoadCover(AlbumNode node, bool force = false)
    {
        if (node.Album.CoverFileId is not { } id)
        {
            node.Cover = null;
            return;
        }
        if (force) ThumbnailLoader.Instance.Invalidate(id);
        node.Cover = await ThumbnailLoader.Instance.LoadAsync(id);
    }

    public async Task RefreshCounts()
    {
        var counts = await Task.Run(() => { try { return Album.GetVisibleCounts(); } catch { return []; } });
        foreach (var album in Albums) album.Count = counts.GetValueOrDefault(album.Id);
    }

    public void Add(Album album)
    {
        var node = MakeNode(album);
        Albums.Add(node);
        RebuildVisible();
        OnPropertyChanged(nameof(IsEmpty));
        _ = LoadCover(node);
    }

    public void Remove(AlbumId albumId)
    {
        if (Find(albumId) is { } node) Albums.Remove(node);
        RebuildVisible();
        OnPropertyChanged(nameof(IsEmpty));
    }

    // ---------------------------------------------------------------------------------
    // Folder trees
    // ---------------------------------------------------------------------------------

    static async Task<FileNode?> FetchFolder(string path, bool recursive = false)
    {
        long sort = Settings.Settings.FolderSort;
        return await Task.Run(() => { try { return FileNode.BuildNodes(path, recursive, sort); } catch { return null; } });
    }

    FolderNode MakeFolder(AlbumNode album, FolderNode? parent, string name, string path, bool hasSubfolders, DateTimeOffset? modified, DateTimeOffset? created)
    {
        var folder = new FolderNode
        {
            Album = album,
            Parent = parent,
            Name = name,
            Path = path,
            HasSubfolders = hasSubfolders,
            Depth = parent is null ? 0 : parent.Depth + 1,
            ModifiedAt = modified,
            CreatedAt = created,
        };
        folder.OnClick = f => _ = ClickFolder(f);
        folder.OnDoubleClick = f => _ = ToggleFolder(f);
        folder.OnToggle = f => _ = ToggleFolder(f);
        folder.Menu = f => FolderMenu?.Invoke(f) ?? Task.FromResult<IReadOnlyList<MenuSpec>>([]);
        return folder;
    }

    /// <summary>Load flags (favorite / excluded) for folders from the catalog.</summary>
    static async Task HydrateFlags(IReadOnlyList<FolderNode> folders)
    {
        var paths = folders.Select(f => f.Path).ToList();
        var flags = await Task.Run(() => paths.Select(p =>
        {
            try { return (AFolder.GetIsFavorite(p) ?? false, AFolder.GetIsExcludedFromSearch(p) ?? false); }
            catch { return (false, false); }
        }).ToList());
        for (int i = 0; i < folders.Count; i++)
        {
            folders[i].IsFavorite = flags[i].Item1;
            folders[i].IsExcluded = flags[i].Item2;
        }
    }

    async Task<List<FolderNode>> LoadChildren(AlbumNode album, FolderNode parent)
    {
        var node = await FetchFolder(parent.Path);
        var children = new List<FolderNode>();
        if (node?.Children is { } list)
            foreach (var child in list)
                children.Add(MakeFolder(album, parent, child.Name, child.Path, child.HasSubfolders, child.ModifiedAt, child.CreatedAt));
        parent.HasSubfolders = node?.HasSubfolders ?? children.Count > 0;
        parent.Children = children;
        await HydrateFlags(children);
        return children;
    }

    /// <summary>Make sure the album's root folder node exists (from disk, or the catalog when offline).</summary>
    async Task EnsureRoot(AlbumNode album, bool forceRefresh = false)
    {
        if (album.Root is not null && !forceRefresh) return;
        album.IsAccessible = await Task.Run(() => { try { return LibraryOperations.CheckAlbumAccessibility(album.Id); } catch { return false; } });
        if (album.IsAccessible)
        {
            var root = await FetchFolder(album.Album.Path);
            if (root is null) return;
            var rootNode = MakeFolder(album, null, root.Name, root.Path, root.HasSubfolders, root.ModifiedAt, root.CreatedAt);
            var children = new List<FolderNode>();
            foreach (var child in root.Children ?? [])
                children.Add(MakeFolder(album, rootNode, child.Name, child.Path, child.HasSubfolders, child.ModifiedAt, child.CreatedAt));
            rootNode.Children = children;
            await HydrateFlags([rootNode, .. children]);
            album.Root = rootNode;
        }
        else
        {
            // Offline album: build the tree from cached folder records.
            var records = await Task.Run(() => { try { return AFolder.GetAll().Where(f => f.AlbumId == album.Id).ToList(); } catch { return []; } });
            var rootNode = MakeFolder(album, null, Fmt.FolderName(album.Album.Path), album.Album.Path, records.Count > 1, null, null);
            BuildTreeFromRecords(album, rootNode, records);
            album.Root = rootNode;
        }
    }

    void BuildTreeFromRecords(AlbumNode album, FolderNode root, IReadOnlyList<AFolder> records)
    {
        var nodes = new Dictionary<string, FolderNode>(StringComparer.Ordinal) { [root.Path] = root };
        foreach (var record in records.Where(r => r.Path != root.Path).OrderBy(r => r.Path.Length))
        {
            var parentPath = Fmt.FolderPath(record.Path);
            if (!nodes.TryGetValue(parentPath, out var parent)) continue;
            var node = MakeFolder(album, parent, record.Name, record.Path, false, record.ModifiedAt, record.CreatedAt);
            node.IsFavorite = record.IsFavorite == true;
            node.IsExcluded = record.IsExcludedFromSearch == true;
            (parent.Children ??= []).Add(node);
            parent.HasSubfolders = true;
            nodes[record.Path] = node;
        }
        foreach (var node in nodes.Values) node.Children ??= [];
        root.IsFavorite = records.FirstOrDefault(r => r.Path == root.Path)?.IsFavorite == true;
    }

    /// <summary>Recompute the visible folder rows of an album.</summary>
    public void RebuildFolders(AlbumNode album)
    {
        var rows = new List<FolderNode>();
        if (IsFiltering && _filterVisible.TryGetValue(album.Id, out var visible))
        {
            void AddFiltered(FolderNode node)
            {
                if (!visible.Contains(node.Path)) return;
                node.IsMatched = _filterMatched.TryGetValue(album.Id, out var m) && m.Contains(node.Path);
                node.IsDimmed = !node.IsMatched;
                rows.Add(node);
                foreach (var child in node.Children ?? []) AddFiltered(child);
            }
            if (album.Root is not null) AddFiltered(album.Root);
        }
        else
        {
            void Add(FolderNode node)
            {
                node.IsMatched = false;
                node.IsDimmed = false;
                rows.Add(node);
                if (node.IsExpanded && !node.IsExcluded) foreach (var child in node.Children ?? []) Add(child);
            }
            if (album.Root is not null) Add(album.Root);
        }
        album.Folders.Clear();
        foreach (var row in rows) album.Folders.Add(row);
        album.RaiseFoldersChanged();
    }

    async Task ToggleAlbum(AlbumNode album, bool? expand = null, bool forceRefresh = false)
    {
        if (IsFiltering) return;
        bool willExpand = expand ?? !album.IsExpanded;
        album.IsExpanded = willExpand;
        if (willExpand)
        {
            await EnsureRoot(album, forceRefresh);
            if (album.Root is not null && !album.Root.IsExpanded && !album.Root.HasSubfolders) album.Root.IsExpanded = true;
        }
        RebuildFolders(album);
    }

    async Task ToggleFolder(FolderNode folder, bool? expand = null, bool forceRefresh = false)
    {
        if (folder.IsExcluded || IsFiltering) return;
        if (!forceRefresh && !folder.HasSubfolders && expand != true) return;
        folder.IsExpanded = expand ?? !folder.IsExpanded;
        if (folder.IsExpanded && (folder.Children is null || forceRefresh)) await LoadChildren(folder.Album, folder);
        RebuildFolders(folder.Album);
    }

    // ---------------------------------------------------------------------------------
    // Selection
    // ---------------------------------------------------------------------------------

    public void UpdateSelection()
    {
        if (Mode == AlbumTreeMode.Main)
        {
            var s = State.Album;
            bool mainActive = LibrarySession.Current.ActivePane != "collection";
            foreach (var album in Albums)
            {
                album.IsSelected = album.Id == s.Id && s.Selected;
                album.ContainsSelection = album.Id == s.Id && !s.Selected;
                foreach (var folder in album.Folders) folder.IsSelected = album.Id == s.Id && !s.Selected && folder.Path == s.FolderPath;
            }
            _ = mainActive;
        }
        else
        {
            foreach (var album in Albums)
            {
                album.IsSelected = album.Id == DestAlbumId && DestAlbumSelected;
                album.ContainsSelection = album.Id == DestAlbumId && !DestAlbumSelected;
                foreach (var folder in album.Folders) folder.IsSelected = album.Id == DestAlbumId && !DestAlbumSelected && folder.Path == DestFolderPath;
            }
        }
    }

    async Task ClickAlbum(AlbumNode album)
    {
        if (Mode == AlbumTreeMode.Destination)
        {
            await ToggleAlbum(album);
            return;
        }
        _folderRequest++;
        State.Album.Id = album.Id;
        State.Album.FolderPath = album.Album.Path;
        State.Album.Selected = true;
        UpdateSelection();
        LibrarySession.Current.ActivePane = "main";
        Nav.Activate(new CountRequest("album", album.Id.ToString()));
        await EnsureRoot(album);
        if (album.Root is { HasSubfolders: false } && !album.IsExpanded)
        {
            album.IsExpanded = true;
            album.Root.IsExpanded = true;
        }
        RebuildFolders(album);
        UpdateSelection();
    }

    async Task DoubleClickAlbum(AlbumNode album)
    {
        await ClickAlbum(album);
        await ToggleAlbum(album);
    }

    public async Task ClickFolder(FolderNode folder)
    {
        if (Mode == AlbumTreeMode.Destination)
        {
            DestAlbumId = folder.Album.Id;
            DestFolderPath = folder.Path;
            DestFolderId = null;
            DestAlbumSelected = false;
            UpdateSelection();
            return;
        }
        int request = ++_folderRequest;
        var previous = (State.Album.Id, State.Album.FolderId, State.Album.FolderPath, State.Album.Selected);
        bool restoring = State.Album.Id == folder.Album.Id && State.Album.FolderPath == folder.Path && !State.Album.Selected;
        State.Album.Id = folder.Album.Id;
        if (!restoring) State.Album.FolderId = null;
        State.Album.FolderPath = folder.Path;
        State.Album.Selected = false;
        UpdateSelection();
        var albumId = folder.Album.Id;
        var path = folder.Path;
        AFolder? result = await Task.Run(() => { try { return FileOperations.SelectFolder(albumId, path); } catch { return null; } });
        if (request != _folderRequest) return;
        if (result is not null)
        {
            State.Album.FolderId = result.Id;
            State.Album.FolderPath = result.Path;
            if (result.Path != path) folder.UpdatePath(path, result.Path);
        }
        else
        {
            (State.Album.Id, State.Album.FolderId, State.Album.FolderPath, State.Album.Selected) = previous;
        }
        UpdateSelection();
        LibrarySession.Current.ActivePane = "main";
        Nav.Activate(new CountRequest("album-folder", State.Album.FolderPath));
    }

    /// <summary>Expand an album down to a folder and select it (clickFinalSubFolder).</summary>
    public async Task RevealFolder(AlbumId albumId, string? folderPath)
    {
        var album = Find(albumId);
        if (album is null || string.IsNullOrEmpty(folderPath)) return;
        bool selectAlbum = Mode == AlbumTreeMode.Main && State.Album.Selected && State.Album.Id == albumId && folderPath == album.Album.Path;
        if (selectAlbum)
        {
            await ClickAlbum(album);
            return;
        }
        await ToggleAlbum(album, expand: true, forceRefresh: true);
        if (album.Root is null) return;
        var current = album.Root;
        if (!Fmt.IsWithinRootPath(folderPath, album.Root.Path))
        {
            await ClickFolder(current);
            return;
        }
        var relative = folderPath[album.Root.Path.TrimEnd('\\', '/').Length..].Split(Fmt.Separator, StringSplitOptions.RemoveEmptyEntries);
        current.IsExpanded = relative.Length > 0 || !current.HasSubfolders;
        foreach (var segment in relative)
        {
            if (current.Children is null) await LoadChildren(album, current);
            var next = current.Children?.FirstOrDefault(c => c.Name == segment);
            if (next is null) break;
            current.IsExpanded = true;
            current = next;
        }
        RebuildFolders(album);
        if (Mode == AlbumTreeMode.Main && !(State.Album.Selected && State.Album.Id == albumId)) await ClickFolder(current);
        else UpdateSelection();
        FolderRevealed?.Invoke(current);
    }

    /// <summary>A folder was revealed (the view scrolls it into view).</summary>
    public event Action<FolderNode>? FolderRevealed;

    // ---------------------------------------------------------------------------------
    // Scanning
    // ---------------------------------------------------------------------------------

    void ToggleScan(AlbumNode album)
    {
        var state = IndexingService.Instance.GetState(album.Id);
        if (state is AlbumScanState.Scanning or AlbumScanState.Queued) IndexingService.Instance.Cancel(album.Id);
        else if (album.IsAccessible) IndexingService.Instance.Enqueue(album.Id);
    }

    async Task OnIndexFinished(AlbumId albumId)
    {
        if (Find(albumId) is not { } node) return;
        var updated = await Task.Run(() => { try { return LibraryOperations.GetAlbum(albumId); } catch { return null; } });
        if (updated is not null)
        {
            node.Album = updated;
            UpdateScanState(node);
            await LoadCover(node);
            if (node.IsExpanded) await ToggleAlbum(node, true, true);
        }
        _allFolders = null;
        if (IsFiltering) await ApplyFilter();
        _ = RefreshCounts();
    }

    async Task OnCoverChanged(AlbumCoverChanged e)
    {
        if (Find(e.AlbumId) is not { } node) return;
        if (e.FileId is { } fileId) node.Album.CoverFileId = fileId;
        else
        {
            var updated = await Task.Run(() => { try { return Album.GetAlbumById(e.AlbumId); } catch { return null; } });
            if (updated is not null) node.Album.CoverFileId = updated.CoverFileId;
        }
        await LoadCover(node, force: true);
    }

    async Task OnAlbumsRefreshed(ViewModels.AlbumsRefreshed e)
    {
        foreach (var updated in e.Albums)
        {
            if (updated.Id is not { } id || Find(id) is not { } node) continue;
            var previousCover = node.Album.CoverFileId;
            node.Album = updated;
            node.Name = updated.Name;
            node.Description = updated.Description;
            UpdateScanState(node);
            if (updated.CoverFileId != previousCover) _ = LoadCover(node, true);
            if (e.RefreshFolders && node.IsExpanded) await ToggleAlbum(node, true, true);
        }
        _allFolders = null;
        _ = RefreshCounts();
    }

    void OnPathsMigrated(List<FolderPathMigration> migrations)
    {
        foreach (var m in migrations)
        {
            if (Find(m.AlbumId) is not { Root: { } root }) continue;
            root.UpdatePath(m.OldPath, m.NewPath);
            if (State.Album.Id == m.AlbumId && !State.Album.Selected && State.Album.FolderPath == m.OldPath) State.Album.FolderPath = m.NewPath;
        }
        _allFolders = null;
    }

    void OnCountAvailable(CountRequest request, long count)
    {
        if (request.Source == "album" && long.TryParse(request.Key, out var id) && id > 0 && Find(new AlbumId(id)) is { } album) album.Count = count;
        else if (request.Source == "album-folder")
        {
            foreach (var a in Albums)
                foreach (var f in a.Folders)
                    if (f.Path == request.Key) f.FileCount = count;
        }
    }

    // ---------------------------------------------------------------------------------
    // Folder search filter
    // ---------------------------------------------------------------------------------

    readonly Dictionary<AlbumId, HashSet<string>> _filterVisible = new();
    readonly Dictionary<AlbumId, HashSet<string>> _filterMatched = new();

    partial void OnFolderSearchChanged(string value) => _ = ApplyFilter();
    partial void OnFavoritesOnlyChanged(bool value) => _ = ApplyFilter();

    [RelayCommand]
    void ClearFolderSearch() => FolderSearch = "";

    [RelayCommand]
    void ToggleFavoritesOnly() => FavoritesOnly = !FavoritesOnly;

    async Task ApplyFilter()
    {
        OnPropertyChanged(nameof(IsFiltering));
        if (!IsFiltering)
        {
            _filterVisible.Clear();
            _filterMatched.Clear();
            RebuildVisible();
            foreach (var album in Albums) RebuildFolders(album);
            return;
        }
        IsFolderSearchLoading = true;
        _allFolders ??= await Task.Run(() => { try { return LibraryOperations.GetAllAlbumFolders(); } catch { return []; } });
        IsFolderSearchLoading = false;
        var query = FolderSearch.Trim().ToLowerInvariant();
        _filterVisible.Clear();
        _filterMatched.Clear();
        foreach (var album in Albums)
        {
            var records = _allFolders.Where(f => f.AlbumId == album.Id).ToList();
            var root = records.FirstOrDefault(f => f.Path == album.Album.Path);
            bool rootMatches = query.Length > 0 && (!FavoritesOnly || root?.IsFavorite == true)
                               && Fmt.FolderName(album.Album.Path).ToLowerInvariant().Contains(query);
            bool rootVisible = rootMatches || (query.Length == 0 && FavoritesOnly && root?.IsFavorite == true);
            var candidates = records.Where(f => f.Path != album.Album.Path && (!FavoritesOnly || f.IsFavorite == true));
            var visible = new HashSet<string>(StringComparer.Ordinal);
            var matched = new HashSet<string>(StringComparer.Ordinal);
            foreach (var folder in candidates)
            {
                var relative = folder.Path.Length > album.Album.Path.Length ? folder.Path[album.Album.Path.Length..].TrimStart('\\', '/') : folder.Path;
                bool isMatch = query.Length == 0 || folder.Name.ToLowerInvariant().Contains(query)
                               || ((query.Contains('/') || query.Contains('\\')) && relative.ToLowerInvariant().Contains(query));
                if (!isMatch) continue;
                matched.Add(folder.Path);
                var ancestor = folder.Path;
                while (ancestor.StartsWith(album.Album.Path, StringComparison.Ordinal) && ancestor != album.Album.Path)
                {
                    visible.Add(ancestor);
                    ancestor = Fmt.FolderPath(ancestor);
                }
            }
            if (!rootVisible && visible.Count == 0) continue;
            visible.Add(album.Album.Path);
            if (rootMatches) matched.Add(album.Album.Path);
            _filterVisible[album.Id] = visible;
            _filterMatched[album.Id] = matched;
            // The filtered tree is built from catalog records so it is complete without expanding.
            var rootNode = MakeFolder(album, null, Fmt.FolderName(album.Album.Path), album.Album.Path, true, null, null);
            BuildTreeFromRecords(album, rootNode, records.Where(r => visible.Contains(r.Path)).ToList());
            rootNode.IsFavorite = root?.IsFavorite == true;
            album.Root = null;
            _filteredRoots[album.Id] = rootNode;
        }
        RebuildVisible();
        foreach (var album in VisibleAlbums)
        {
            var saved = album.Root;
            album.Root = _filteredRoots.GetValueOrDefault(album.Id) ?? saved;
            album.IsExpanded = true;
            RebuildFolders(album);
            album.Root = saved;
        }
        UpdateSelection();
    }

    readonly Dictionary<AlbumId, FolderNode> _filteredRoots = new();

    void RebuildVisible()
    {
        VisibleAlbums.Clear();
        foreach (var album in Albums)
            if (!IsFiltering || _filterVisible.ContainsKey(album.Id)) VisibleAlbums.Add(album);
        if (!IsFiltering)
        {
            foreach (var album in Albums)
            {
                if (album.Root is null && album.IsExpanded) _ = ToggleAlbum(album, true);
            }
        }
        OnPropertyChanged(nameof(NoMatches));
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>Invalidate cached folder records (after folder changes).</summary>
    public void InvalidateFolderCache()
    {
        _allFolders = null;
        if (IsFiltering) _ = ApplyFilter();
    }

    public async Task RefreshFolder(FolderNode folder) => await ToggleFolder(folder, true, true);
}
