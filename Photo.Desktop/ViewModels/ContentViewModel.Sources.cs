using System.Text.RegularExpressions;
using Avalonia.Threading;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Models;
using Photo.Desktop.Services;

namespace Photo.Desktop.ViewModels;

public sealed partial class ContentViewModel
{
    string _lastSyncedFolder = "";
    int _contentUpdateSeq;

    sealed record ViewBackup(ContentQuery Query, string Title, int SelectedIndex, double ScrollOffset);
    ViewBackup? _backup;

    /// <summary>The grid scroll offset (kept in sync by the view, restored after temp views).</summary>
    public double ScrollOffset { get; set; }

    public CustomSmartAlbumState? ActiveSmartAlbum =>
        State.SmartAlbum.Type == "custom" && State.SmartAlbum.Id is { } id
            ? State.SmartAlbums.FirstOrDefault(a => a.Id == id.ToString())
            : null;

    QueryParams MakeParams(Action<QueryParams>? customize = null)
    {
        var p = new QueryParams
        {
            SearchFileType = Settings.Search.FileType,
            SortType = Settings.Search.SortType,
            SortOrder = Settings.Search.SortOrder,
            RandomSeed = CreateRandomSeed(),
            CalendarSort = Settings.Settings.CalendarSort,
            FolderSort = Settings.Settings.FolderSort,
            CategorySort = Settings.Settings.CategorySort,
            Rating = -1,
            CullingFlag = -1,
        };
        customize?.Invoke(p);
        p.GroupBy = EffectiveGroupBy;
        return p;
    }

    int BeginRequest()
    {
        _updateTimer?.Stop();
        int requestId = ++_requestId;
        ContentReady = false;
        ImageSearchError = false;
        ImageSearchLanguageUnsupported = false;
        return requestId;
    }

    /// <summary>Re-query for the current sidebar selection (updateContent).</summary>
    public async Task UpdateContent(bool force = false)
    {
        int seq = ++_contentUpdateSeq;
        TempViewMode = "none";
        _backup = null;
        QuickViewVisible = false;
        StopSlideShow();
        IsCurrentFolderExcluded = false;
        IsCurrentFolderMissing = false;

        int requestId = BeginRequest();
        ClearRows();
        IsLoading = true;
        OnPropertyChanged(nameof(IsScanStreamingMode));

        if (Session.ActivePane == "collection")
        {
            if (State.Collection.SelectedId is not { } collectionId)
            {
                Title = L.Get("collection.title");
                ShowEmpty(requestId);
                UpdateTitleIcon();
                return;
            }
            var collections = await Task.Run(() => { try { return ACollection.List(); } catch { return []; } });
            if (requestId != _requestId) return;
            var collection = collections.FirstOrDefault(c => c.Id == collectionId);
            if (collection is null)
            {
                State.Collection.SelectedId = null;
                Title = L.Get("collection.title");
                ShowEmpty(requestId);
                UpdateTitleIcon();
                return;
            }
            Title = string.IsNullOrEmpty(collection.Name) ? L.Get("collection.title") : collection.Name;
            UpdateTitleIcon();
            var p = MakeParams();
            await LoadQuery(new ContentQuery { Source = QuerySource.Collection, CollectionId = collectionId, Params = p }, requestId);
            return;
        }

        switch (Settings.Main.SidebarIndex)
        {
            case Sidebar.Library:
                await UpdateLibraryContent(requestId);
                break;
            case Sidebar.Album:
                await UpdateAlbumContent(requestId, force);
                break;
            case Sidebar.SmartAlbum:
                if (ActiveSmartAlbum is { } smart)
                {
                    Title = smart.Name;
                    UpdateTitleIcon();
                    await LoadSmartAlbum(smart, requestId);
                }
                else
                {
                    Title = "";
                    ShowEmpty(requestId);
                }
                break;
            case Sidebar.Search:
                if (!string.IsNullOrEmpty(State.Search.SearchText))
                {
                    Title = $"{L.Get("search.title")} - {State.Search.SearchText}";
                    UpdateTitleIcon();
                    await LoadUnifiedSearch(State.Search.SearchText, requestId);
                }
                else
                {
                    Title = L.Get("search.title");
                    ShowEmpty(requestId);
                }
                break;
            case Sidebar.Calendar:
                if (State.Calendar.Year is not { } year)
                {
                    Title = "";
                    ShowEmpty(requestId);
                    break;
                }
                int month = State.Calendar.Month ?? -1, day = State.Calendar.Date ?? -1;
                Title = month == -1
                    ? Fmt.Date(year, 1, 1, L.Get("format.year"))
                    : day == -1 ? Fmt.Date(year, month, 1, L.Get("format.month"))
                    : Fmt.Date(year, month, day, L.Get("format.date_long"));
                var range = Fmt.CalendarRange(year, month, day);
                UpdateTitleIcon();
                await LoadQuery(new ContentQuery { Params = MakeParams(p => p.Date = range) }, requestId);
                break;
            case Sidebar.Tag:
                if (State.Tag.GroupId is { } groupId)
                {
                    var name = await Task.Run(() => { try { return TagGroups.GetName(groupId); } catch { return null; } });
                    if (requestId != _requestId) return;
                    if (string.IsNullOrEmpty(name)) { Title = ""; ShowEmpty(requestId); break; }
                    Title = name;
                    UpdateTitleIcon();
                    await LoadQuery(new ContentQuery { Params = MakeParams(p => p.TagGroupId = groupId) }, requestId);
                }
                else if (State.Tag.Id is { } tagId)
                {
                    var name = await Task.Run(() => { try { return ATag.GetName(tagId, true); } catch { return null; } });
                    if (requestId != _requestId) return;
                    if (string.IsNullOrEmpty(name)) { Title = ""; ShowEmpty(requestId); break; }
                    Title = name;
                    UpdateTitleIcon();
                    await LoadQuery(new ContentQuery { Params = MakeParams(p => p.TagId = tagId) }, requestId);
                }
                else
                {
                    Title = "";
                    ShowEmpty(requestId);
                }
                break;
            case Sidebar.Person:
                if (State.Person.Id is { } personId)
                {
                    Title = string.IsNullOrEmpty(State.Person.Name) ? L.Get("sidebar.people") : State.Person.Name;
                    UpdateTitleIcon();
                    await LoadQuery(new ContentQuery { Params = MakeParams(p => p.PersonId = personId) }, requestId);
                }
                else
                {
                    Title = "";
                    ShowEmpty(requestId);
                }
                break;
            case Sidebar.Location:
                if (State.Location.Admin1 is { } admin1)
                {
                    var name = State.Location.Name;
                    Title = string.IsNullOrEmpty(name) ? admin1 : $"{admin1} > {name}";
                    UpdateTitleIcon();
                    await LoadQuery(new ContentQuery { Params = MakeParams(p => { p.LocationAdmin1 = admin1; p.LocationName = name ?? ""; }) }, requestId);
                }
                else
                {
                    Title = "";
                    ShowEmpty(requestId);
                }
                break;
            case Sidebar.Camera:
                if (!Settings.Camera.IsCamera)
                {
                    if (State.Camera.LensMake is not { } lensMake) { Title = ""; ShowEmpty(requestId); break; }
                    var lensModel = State.Camera.LensModel;
                    Title = string.IsNullOrEmpty(lensModel) ? lensMake : $"{lensMake} > {lensModel}";
                    UpdateTitleIcon();
                    await LoadQuery(new ContentQuery { Params = MakeParams(p => { p.LensMake = lensMake; p.LensModel = lensModel ?? ""; }) }, requestId);
                }
                else
                {
                    if (State.Camera.Make is not { } make) { Title = ""; ShowEmpty(requestId); break; }
                    var model = State.Camera.Model;
                    Title = string.IsNullOrEmpty(model) ? make : $"{make} > {model}";
                    UpdateTitleIcon();
                    await LoadQuery(new ContentQuery { Params = MakeParams(p => { p.Make = make; p.Model = model ?? ""; }) }, requestId);
                }
                break;
        }
        UpdateTitleIcon();
        if (seq == _contentUpdateSeq && _files.Length == 0 && requestId == _requestId && !IsLoading) ContentReady = true;
    }

    async Task UpdateLibraryContent(int requestId)
    {
        switch (State.Library.Item)
        {
            case LibItem.Favorites:
                Title = L.Get("favorite.files");
                UpdateTitleIcon();
                await LoadQuery(new ContentQuery { Params = MakeParams(p => p.IsFavorite = true) }, requestId);
                break;
            case LibItem.Today:
                Title = L.Get("library.on_this_day");
                UpdateTitleIcon();
                await LoadQuery(new ContentQuery { Params = MakeParams(p => { p.Date = new DateFilter.OnThisDay(); p.CalendarSort = 1; }) }, requestId);
                break;
            case LibItem.Ratings:
            {
                int rating = State.Rating.Item ?? Rate.None;
                if (rating == Rate.All) Title = $"{L.Get("rating.title")} > {L.Get("rating.rated")}";
                else if (rating == Rate.Unrated) Title = $"{L.Get("rating.title")} > {L.Get("rating.unrated")}";
                else if (rating > 0) Title = $"{L.Get("rating.title")} > {L.Get(RatingKey(rating))}";
                else
                {
                    Title = L.Get("rating.title");
                    ShowEmpty(requestId);
                    break;
                }
                UpdateTitleIcon();
                await LoadQuery(new ContentQuery { Params = MakeParams(p => p.Rating = rating) }, requestId);
                break;
            }
            case LibItem.Culling:
            {
                var item = State.Culling.Item;
                var label = item == "pick" ? L.Get("culling.picks") : item == "reject" ? L.Get("culling.rejected") : L.Get("culling.unreviewed");
                Title = $"{L.Get("culling.title")} > {label}";
                UpdateTitleIcon();
                int flag = item == "pick" ? 1 : item == "reject" ? 2 : 0;
                await LoadQuery(new ContentQuery { Params = MakeParams(p => p.CullingFlag = flag) }, requestId);
                break;
            }
            case LibItem.Subjects:
            {
                if (SubjectTaxonomy.Find(State.Library.SmartId) is not { } subject)
                {
                    Title = L.Get("subject.title");
                    ShowEmpty(requestId);
                    break;
                }
                var parent = SubjectTaxonomy.ParentOf(subject.Id);
                Title = parent is null
                    ? $"{L.Get("subject.title")} > {L.Get($"subject.items.{subject.Id}")}"
                    : $"{L.Get("subject.title")} > {L.Get($"subject.items.{parent}")} > {L.Get($"subject.items.{subject.Id}")}";
                UpdateTitleIcon();
                await LoadQuery(new ContentQuery { Params = MakeParams(p => p.Subject = subject.Id) }, requestId);
                break;
            }
            default:
                Title = L.Get("library.all_files");
                UpdateTitleIcon();
                await LoadQuery(new ContentQuery { Params = MakeParams() }, requestId);
                break;
        }
    }

    async Task UpdateAlbumContent(int requestId, bool force)
    {
        if (State.Album.Id is not { } albumId)
        {
            Title = L.Get("library.all_files");
            UpdateTitleIcon();
            await LoadQuery(new ContentQuery { Params = MakeParams() }, requestId);
            return;
        }
        Album? album = await Task.Run(() =>
        {
            try
            {
                var a = LibraryOperations.GetAlbum(albumId);
                a.IsAccessible = LibraryOperations.CheckAlbumAccessibility(albumId);
                return a;
            }
            catch { return null; }
        });
        if (requestId != _requestId) return;
        if (album is null)
        {
            Title = "";
            ShowEmpty(requestId);
            return;
        }
        if (IsScanStreamingMode)
        {
            Title = album.Name;
            UpdateTitleIcon();
            await EnterScanStreaming(requestId);
            return;
        }
        if (State.Album.Selected)
        {
            Title = album.Name;
            UpdateTitleIcon();
            if (!album.IsAccessible)
            {
                IsCurrentFolderMissing = true;
                ShowEmpty(requestId);
                return;
            }
            var root = State.Album.FolderPath;
            await LoadQuery(new ContentQuery { Params = MakeParams(p => p.SearchAllSubfolders = string.IsNullOrEmpty(root) ? album.Path : root) }, requestId);
            return;
        }

        var folderPath = State.Album.FolderPath ?? "";
        var folderId = State.Album.FolderId;
        Title = Fmt.FolderBreadcrumb(folderPath, album.Path);
        UpdateTitleIcon();
        bool accessible = !string.IsNullOrEmpty(folderPath) && await Task.Run(() => Utils.DirectoryAccessible(folderPath));
        if (requestId != _requestId) return;
        if (!accessible)
        {
            IsCurrentFolderMissing = true;
            ShowEmpty(requestId);
            return;
        }
        _ = Task.Run(() => { try { return AFolder.GetIsExcludedFromSearch(folderPath) ?? false; } catch { return false; } })
            .ContinueWith(t => { if (t.IsCompletedSuccessfully && requestId == _requestId) Dispatcher.UIThread.Post(() => IsCurrentFolderExcluded = t.Result); });

        QueryParams FolderParams() => MakeParams(p =>
        {
            if (Settings.Settings.ShowSubfolderFiles) p.SearchAllSubfolders = folderPath;
            else p.SearchFolder = folderPath;
        });

        var syncKey = $"{album.Id}:{folderId}:{folderPath}";
        if (folderId is { } syncFolderId && (force || _lastSyncedFolder != syncKey))
        {
            _lastSyncedFolder = syncKey;
            bool group = Settings.Settings.GroupRawJpegPairs;
            _ = Task.Run(() => Utils.SyncSingleFolder(albumId, syncFolderId, folderPath, group)).ContinueWith(t =>
            {
                if (!t.IsCompletedSuccessfully) return;
                var result = t.Result;
                Dispatcher.UIThread.Post(() =>
                {
                    if (result.FolderPathMigrations.Count > 0) AppEvents.Publish("album-folder-paths-migrated", result.FolderPathMigrations);
                    if (Settings.Main.SidebarIndex != Sidebar.Album || State.Album.FolderId != folderId || State.Album.FolderPath != folderPath) return;
                    if (result.DirtyFolderCount > 0)
                    {
                        int refreshId = BeginRequest();
                        _pendingInitialIndex = SelectedIndex;
                        ClearRows();
                        _ = LoadQuery(new ContentQuery { Params = FolderParams() }, refreshId);
                    }
                });
            });
        }
        await LoadQuery(new ContentQuery { Params = FolderParams() }, requestId);
    }

    // ---------------------------------------------------------------------------------
    // Smart albums
    // ---------------------------------------------------------------------------------

    public SmartQueryParams BuildSmartParams(CustomSmartAlbumState album) => new()
    {
        Version = album.Query.Version,
        Match = album.Query.Match == "any" ? "any" : "all",
        Rules = album.Query.Rules.Select(r => new SmartRule { Id = r.Id, Field = r.Field, Operator = r.Operator, Value = r.Value?.DeepClone() }).ToList(),
        SortType = album.Sort.Type,
        SortOrder = album.Sort.Order,
        RandomSeed = CreateRandomSeed(),
        FolderSort = Settings.Settings.FolderSort,
        CalendarSort = Settings.Settings.CalendarSort,
        CategorySort = Settings.Settings.CategorySort,
        GroupBy = EffectiveGroupBy,
    };

    async Task LoadSmartAlbum(CustomSmartAlbumState album, int requestId)
    {
        if (album.Query.Rules.Count == 0)
        {
            ShowEmpty(requestId);
            return;
        }
        var smart = BuildSmartParams(album);
        _ = UpdateSmartAlbumCover(album, smart, requestId);
        await LoadQuery(new ContentQuery { Source = QuerySource.Smart, Smart = smart }, requestId);
    }

    async Task UpdateSmartAlbumCover(CustomSmartAlbumState album, SmartQueryParams smart, int requestId)
    {
        var first = await Task.Run(() => { try { return AFile.GetSmartQueryFiles(smart, 0, 1).FirstOrDefault(); } catch { return null; } });
        if (requestId != _requestId || ActiveSmartAlbum?.Id != album.Id) return;
        var cover = first?.Id;
        if (album.CoverFileId == cover) return;
        album.CoverFileId = cover;
        Session.Save();
        AppEvents.Publish("smart-albums-changed");
    }

    // ---------------------------------------------------------------------------------
    // AI / text search
    // ---------------------------------------------------------------------------------

    /// <summary>True when the text contains letters outside the Latin script (the default CLIP model is English-only).</summary>
    static bool HasNonLatinLetters(string text) =>
        text.Any(c => char.IsLetter(c) && !(c <= 'ɏ' || (c >= 'Ḁ' && c <= 'ỿ') || (c >= 'Ⱡ' && c <= 'Ɀ')
                                          || (c >= '꜠' && c <= 'ꟿ') || (c >= 'Ａ' && c <= 'ｚ')));

    async Task LoadImageSearch(string searchText, FileId? fileId, int requestId, float? thresholdOverride = null)
    {
        float threshold = thresholdOverride
                          ?? (fileId is not null ? UiSettings.SimilarImageSearchThreshold : UiSettings.ImageSearchThresholds[Math.Clamp(Settings.Settings.ImageSearch.ThresholdIndex, 0, 3)]);
        var parameters = new ImageSearchParams
        {
            SearchText = searchText,
            FileId = fileId,
            Threshold = threshold,
            FileType = TempViewMode == "similar" ? 0 : Settings.Search.FileType,
        };
        IsLoading = true;
        try
        {
            var model = Settings.Settings.ImageSearch.Model;
            var files = await Task.Run(() =>
            {
                if (searchText.Length > 0) AiEngine.Instance.SetTextModel(model == 1 ? ImageSearchTextModel.Multilingual : ImageSearchTextModel.Default);
                return AFile.SearchSimilarImages(parameters);
            });
            if (requestId != _requestId) return;
            var visible = files.Where(f => f.AlbumVisible).ToList();
            ApplyInMemory(visible, new ContentQuery { Source = QuerySource.Search, SearchFiles = visible });
            Nav.PublishCount(visible.Count);
        }
        catch (Exception e)
        {
            Log.Error($"Image search failed: {e.Message}");
            if (requestId == _requestId)
            {
                ImageSearchError = true;
                ClearRows();
            }
        }
        finally
        {
            if (requestId == _requestId)
            {
                IsLoading = false;
                ContentReady = true;
                OnPropertyChanged(nameof(EmptyMessage));
                OnPropertyChanged(nameof(EmptyHint));
            }
        }
    }

    /// <summary>File-name/comment matches first, then visual (CLIP) matches, as two groups.</summary>
    async Task LoadUnifiedSearch(string searchText, int requestId)
    {
        var textParams = MakeParams(p =>
        {
            p.SortType = 3;
            p.SortOrder = 0;
            p.SearchFileName = searchText;
        });
        textParams.GroupBy = 0;
        bool unsupported = Settings.Settings.ImageSearch.Model == 0 && HasNonLatinLetters(searchText);
        ImageSearchLanguageUnsupported = unsupported;
        var visualParams = new ImageSearchParams
        {
            SearchText = searchText,
            FileId = null,
            Threshold = UiSettings.ImageSearchThresholds[Math.Clamp(Settings.Settings.ImageSearch.ThresholdIndex, 0, 3)],
            FileType = Settings.Search.FileType,
        };
        IsLoading = true;
        bool visualFailed = false;
        int model = Settings.Settings.ImageSearch.Model;
        try
        {
            var textTask = Task.Run(() => { try { return AFile.GetQueryFiles(textParams, 0, 0); } catch { return []; } });
            var visualTask = unsupported
                ? Task.FromResult(new List<AFile>())
                : Task.Run(() =>
                {
                    try
                    {
                        AiEngine.Instance.SetTextModel(model == 1 ? ImageSearchTextModel.Multilingual : ImageSearchTextModel.Default);
                        return AFile.SearchSimilarImages(visualParams);
                    }
                    catch (Exception e)
                    {
                        Log.Error($"Visual search failed: {e.Message}");
                        visualFailed = true;
                        return [];
                    }
                });
            await Task.WhenAll(textTask, visualTask);
            if (requestId != _requestId) return;
            ImageSearchError = visualFailed;
            var textMatches = textTask.Result;
            var textIds = textMatches.Select(f => f.Id).ToHashSet();
            var visualMatches = visualTask.Result.Where(f => !textIds.Contains(f.Id) && f.AlbumVisible).ToList();
            var all = textMatches.Concat(visualMatches).ToList();
            ApplyInMemory(all, new ContentQuery { Source = QuerySource.Search, SearchFiles = all });

            if (!IsFilmstripView && all.Count > 0)
            {
                // Present as two groups: text matches and semantic matches.
                var rows = new List<GridRow?>();
                var groups = new List<GroupedQueryGroup>();
                void AddGroup(string id, string labelKey, string icon, List<AFile> files, int offset)
                {
                    if (files.Count == 0) return;
                    groups.Add(new GroupedQueryGroup { GroupId = id, Label = L.Get(labelKey), Count = files.Count, Size = files.Sum(f => f.Size), RowIndex = rows.Count });
                    _groupMeta[id] = (files.Count, files.Sum(f => f.Size));
                    rows.Add(new GridRow { IsGroup = true, GroupId = id, Label = L.Get(labelKey), Count = files.Count, Icon = icon });
                    for (int i = 0; i < files.Count; i++)
                    {
                        _fileToRow[offset + i] = rows.Count;
                        if (files[i].Id is { } fid) _fileGroup[fid] = id;
                        rows.Add(new GridRow { IsGroup = false, GroupId = id, FileIndex = offset + i });
                    }
                }
                AddGroup("search-text", "search.text_matches", "file-search", textMatches, 0);
                AddGroup("search-visual", "search.semantic_matches", "photo-search", visualMatches, textMatches.Count);
                _rows = rows.ToArray();
                Groups = groups;
                IsGrouped = true;
                RowsReset?.Invoke();
            }
            Nav.PublishCount(all.Count);
        }
        finally
        {
            if (requestId == _requestId)
            {
                IsLoading = false;
                ContentReady = true;
                OnPropertyChanged(nameof(EmptyMessage));
                OnPropertyChanged(nameof(EmptyHint));
            }
        }
    }

    // ---------------------------------------------------------------------------------
    // Temporary views (similar images, person, folder preview, metadata)
    // ---------------------------------------------------------------------------------

    void BeginTempView(string mode, string title)
    {
        if (TempViewMode == "none") _backup = new ViewBackup(_query, Title, SelectedIndex, ScrollOffset);
        TempViewMode = mode;
        QuickViewVisible = false;
        Title = title;
        UpdateTitleIcon();
    }

    public async Task EnterSimilarSearch(FileItem file)
    {
        if (!file.IsImage) return;
        BeginTempView("similar", $"{L.Get("search.similar_images")} - {file.Name}");
        int requestId = BeginRequest();
        ClearRows();
        await LoadImageSearch("", file.Id, requestId);
    }

    public async Task EnterPersonSearch(FileItem file)
    {
        if (!Settings.Settings.Face.Enabled) return;
        var faces = await Task.Run(() => { try { return Face.GetForFile(file.Id); } catch { return []; } });
        var face = faces.FirstOrDefault(f => f.PersonId is not null);
        if (face is null)
        {
            Toast.Info(L.Get("tooltip.not_found.recognized_person"));
            return;
        }
        await EnterPersonTempView(face.PersonId!.Value, face.PersonName ?? "");
    }

    public async Task EnterPersonTempView(PersonId personId, string personName)
    {
        if (!Settings.Settings.Face.Enabled) return;
        BeginTempView("person", string.IsNullOrEmpty(personName) ? L.Get("sidebar.people") : personName);
        State.Person.Id = personId;
        State.Person.Name = string.IsNullOrEmpty(personName) ? null : personName;
        int requestId = BeginRequest();
        ClearRows();
        await LoadQuery(new ContentQuery { Params = MakeParams(p => { p.PersonId = personId; p.SearchFileType = 0; }) }, requestId);
    }

    public async Task EnterAlbumPreview(FileItem file, string? targetFolder = null)
    {
        if (file.File.AlbumId is not { } albumId) return;
        var folderPath = targetFolder ?? Fmt.FolderPath(file.FilePath);
        if (string.IsNullOrEmpty(folderPath)) return;
        if (TempViewMode == "album" && _query.Params.SearchFolder == folderPath) return;
        var album = await Task.Run(() => { try { return Album.GetAlbumById(albumId); } catch { return null; } });
        var title = album is null ? Fmt.FolderName(folderPath) : folderPath == album.Path ? album.Name : Fmt.FolderBreadcrumb(folderPath, album.Path);
        BeginTempView("album", title);
        int requestId = BeginRequest();
        ClearRows();
        await LoadQuery(new ContentQuery { Params = MakeParams(p => p.SearchFolder = folderPath) }, requestId);
    }

    /// <summary>Open a temporary view filtered by clicked metadata (camera / lens / location).</summary>
    public async Task EnterMetadataView(string mode, string title, Action<QueryParams> filter)
    {
        BeginTempView(mode, title);
        int requestId = BeginRequest();
        ClearRows();
        await LoadQuery(new ContentQuery { Params = MakeParams(p => { filter(p); p.SearchFileType = 0; }) }, requestId);
    }

    /// <summary>The map view to restore when leaving a map-cluster temp view.</summary>
    public Controls.MapViewState? MapRestoreView { get; set; }

    /// <summary>Show the photos of a clicked map cluster (openMapClusterTempView).</summary>
    public async Task EnterMapClusterView(List<FileId> fileIds, Controls.MapViewState view)
    {
        MapRestoreView = view;
        BeginTempView("map", L.T("map.photos_in_view", ("count", Fmt.Number(fileIds.Count))));
        int requestId = BeginRequest();
        ClearRows();
        var files = await Task.Run(() => { try { return AFile.GetFilesByIds(fileIds); } catch { return []; } });
        if (requestId != _requestId) return;
        var query = new ContentQuery { Source = QuerySource.Search, SearchFiles = files, Params = _query.Params };
        _pendingInitialIndex = 0;
        ApplyInMemory(files, query);
        IsLoading = false;
        ContentReady = true;
    }

    public async Task ExitTempView()
    {
        if (_backup is not { } backup) return;
        _backup = null;
        TempViewMode = "none";
        Title = backup.Title;
        UpdateTitleIcon();
        int requestId = BeginRequest();
        _pendingInitialIndex = backup.SelectedIndex;
        ClearRows();
        var query = backup.Query;
        if (query.Source == QuerySource.Search)
        {
            ApplyInMemory(query.SearchFiles, query);
            IsLoading = false;
            ContentReady = true;
        }
        else
        {
            await LoadQuery(query, requestId);
        }
        ScrollRestoreRequested?.Invoke(backup.ScrollOffset);
    }

    public event Action<double>? ScrollRestoreRequested;

    /// <summary>Title click: leave the temp view (and jump to its source panel when that makes sense).</summary>
    public async Task TitleClicked()
    {
        switch (TempViewMode)
        {
            case "person":
                Settings.Main.SidebarIndex = Sidebar.Person;
                break;
            case "album":
                if (FileAt(0) is { } first && first.File.AlbumId is { } albumId)
                {
                    Settings.Main.SidebarIndex = Sidebar.Album;
                    State.Album.Id = albumId;
                    State.Album.FolderId = first.File.FolderId;
                    State.Album.FolderPath = Fmt.FolderPath(first.FilePath);
                    State.Album.Selected = false;
                    AppEvents.Publish("expand-album-folder", (albumId, State.Album.FolderPath));
                    Nav.Activate();
                    return;
                }
                break;
            case "none":
                return;
        }
        await ExitTempView();
    }

    /// <summary>Breadcrumb navigation within the title (album folders, location/camera parents).</summary>
    public void TitleSegmentClicked(int segmentIndex)
    {
        var segments = Title.Split(" > ");
        if (segmentIndex >= segments.Length - 1)
        {
            _ = TitleClicked();
            return;
        }
        if (TempViewMode == "album")
        {
            var current = _query.Params.SearchFolder;
            if (string.IsNullOrEmpty(current)) return;
            var parts = current.Split(Fmt.Separator);
            int up = segments.Length - 1 - segmentIndex;
            var target = string.Join(Fmt.Separator, parts.Take(Math.Max(0, parts.Length - up)));
            if (string.IsNullOrEmpty(target) || target == current) return;
            Title = string.Join(" > ", segments.Take(segmentIndex + 1));
            int requestId = BeginRequest();
            ClearRows();
            _ = LoadQuery(new ContentQuery { Params = MakeParams(p => p.SearchFolder = target) }, requestId);
            return;
        }
        switch (Settings.Main.SidebarIndex)
        {
            case Sidebar.Location when segmentIndex == 0:
                State.Location.Name = null;
                Nav.Activate();
                break;
            case Sidebar.Camera when segmentIndex == 0:
                if (Settings.Camera.IsCamera) State.Camera.Model = null;
                else State.Camera.LensModel = null;
                Nav.Activate();
                break;
            case Sidebar.Album:
            {
                var current = State.Album.FolderPath;
                if (string.IsNullOrEmpty(current)) return;
                var parts = current.Split(Fmt.Separator);
                int up = segments.Length - 1 - segmentIndex;
                var target = string.Join(Fmt.Separator, parts.Take(parts.Length - up));
                if (State.Album.Id is { } albumId) AppEvents.Publish("expand-album-folder", (albumId, target));
                break;
            }
        }
    }

    void UpdateTitleIcon()
    {
        if (Session.ActivePane == "collection")
        {
            TitleIcon = "bookmark";
            return;
        }
        TitleIcon = TempViewMode switch
        {
            "similar" => "photo-search",
            "album" => "folder-search",
            "person" => "user-search",
            "camera" => "camera",
            "lens" => "camera-aperture",
            "location" => "map-pin",
            "none" when !string.IsNullOrEmpty(Title) => Settings.Main.SidebarIndex switch
            {
                Sidebar.Library => State.Library.Item switch
                {
                    LibItem.Favorites => "heart-fill",
                    LibItem.Ratings => (State.Rating.Item ?? 0) > 0 || State.Rating.Item == Rate.All ? "star-filled" : "star",
                    LibItem.Culling => State.Culling.Item == "pick" ? "flag-fill" : State.Culling.Item == "reject" ? "flag-off" : "flag",
                    LibItem.Subjects => "bolt",
                    LibItem.Today => "history",
                    _ => "files",
                },
                Sidebar.Album => State.Album.Selected || Settings.Settings.ShowSubfolderFiles ? "folders" : "folder",
                Sidebar.SmartAlbum => "folder-cog",
                Sidebar.Search => "search",
                Sidebar.Calendar => Settings.Calendar.View switch { "months" => "calendar-month", "days" => "calendar-day", _ => "calendar" },
                Sidebar.Tag => "tag",
                Sidebar.Person => "user",
                Sidebar.Location => "map-pin",
                Sidebar.Camera => Settings.Camera.IsCamera ? "camera" : "camera-aperture",
                _ => "files",
            },
            _ => null,
        };
    }

    // ---------------------------------------------------------------------------------
    // Scan streaming: while the selected album is being scanned, show files as they arrive.
    // ---------------------------------------------------------------------------------

    public bool IsScanStreamingMode =>
        Settings.Main.SidebarIndex == Sidebar.Album
        && Session.ActivePane != "collection"
        && State.Album.Id is not null
        && State.Album.Selected
        && IndexingService.Instance.ActiveAlbumId == State.Album.Id
        && IndexingService.Instance.Status != 2;

    async Task EnterScanStreaming(int requestId)
    {
        var root = State.Album.FolderPath;
        var p = MakeParams(q =>
        {
            q.SearchFileType = 0;
            q.SortType = 9;
            q.SortOrder = 0;
            q.SearchAllSubfolders = root;
            q.CalendarSort = 0;
            q.FolderSort = 0;
            q.CategorySort = 0;
        });
        p.GroupBy = 0;
        _query = new ContentQuery { Params = p };
        ApplyFlatResult(0, 0);
        IsLoading = false;
        ContentReady = true;
        await PullScanStreaming(requestId);
    }

    bool _streamPulling;

    /// <summary>Grow the placeholder list to the number of files discovered so far.</summary>
    async Task PullScanStreaming(int requestId)
    {
        if (_streamPulling || requestId != _requestId || !IsScanStreamingMode) return;
        _streamPulling = true;
        try
        {
            var (count, size) = await Task.Run(_query.CountAndSum);
            if (requestId != _requestId) return;
            if (count > _files.Length)
            {
                var grown = new FileItem?[count];
                Array.Copy(_files, grown, _files.Length);
                _files = grown;
                TotalCount = count;
                TotalSize = size;
                OnPropertyChanged(nameof(FileCount));
                RowsReset?.Invoke();
            }
        }
        catch { }
        finally { _streamPulling = false; }
    }

    /// <summary>Called on index progress while streaming.</summary>
    public void OnScanProgress()
    {
        if (!IsScanStreamingMode) return;
        _ = PullScanStreaming(_requestId);
    }
}
