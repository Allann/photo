using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;
using Photo.Desktop.Views.Dialogs;

namespace Photo.Desktop.ViewModels.Panels;

public sealed partial class SmartAlbumItem : ObservableObject, IMenuProvider
{
    public required CustomSmartAlbumState Album { get; init; }
    public string Name => Album.Name;
    [ObservableProperty] public partial Bitmap? Cover { get; set; }
    [ObservableProperty] public partial long Count { get; set; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
    public bool HasCount => Count > 0;
    public string CountText => Fmt.Number(Count);
    public Action<SmartAlbumItem>? OnClick { get; init; }
    public Func<IReadOnlyList<MenuSpec>>? Menu { get; init; }

    partial void OnCountChanged(long value)
    {
        OnPropertyChanged(nameof(HasCount));
        OnPropertyChanged(nameof(CountText));
    }

    [RelayCommand]
    void Click() => OnClick?.Invoke(this);

    public Task<IReadOnlyList<MenuSpec>> GetMenu() => Task.FromResult(Menu?.Invoke() ?? []);
}

/// <summary>Smart albums panel (SmartAlbumList.vue): saved rule-based queries.</summary>
public sealed partial class SmartAlbumPanelViewModel : PanelViewModel
{
    int _countRequest;

    public ObservableCollection<SmartAlbumItem> Items { get; } = [];
    [ObservableProperty] public partial string Search { get; set; } = "";
    public int Total => State.SmartAlbums.Count;
    public bool HasAlbums => Total > 0;
    public bool ShowSearch => Total > 10;
    public bool NoMatches => Total > 0 && Items.Count == 0;

    public SmartAlbumPanelViewModel()
    {
        On("smart-albums-changed", _ => Rebuild());
        On("index_finished", _ => _ = RefreshCounts());
        On("album-updated", _ => _ = RefreshCounts());
        Rebuild();
    }

    partial void OnSearchChanged(string value) => Rebuild();

    public override void OnActivated()
    {
        Rebuild();
        _ = RefreshCounts();
    }

    void Rebuild()
    {
        var query = Search.Trim().ToLowerInvariant();
        var selectedId = State.SmartAlbum.Type == "custom" ? State.SmartAlbum.Id?.ToString() : null;
        var existing = Items.ToDictionary(i => i.Album.Id);
        Items.Clear();
        foreach (var album in State.SmartAlbums)
        {
            if (query.Length > 0 && !album.Name.ToLowerInvariant().Contains(query)) continue;
            SmartAlbumItem? item = existing.GetValueOrDefault(album.Id);
            if (item is null || !ReferenceEquals(item.Album, album))
            {
                SmartAlbumItem? created = null;
                created = new SmartAlbumItem
                {
                    Album = album,
                    Count = album.Count ?? 0,
                    OnClick = i => Select(i),
                    Menu = () => ItemMenu(created!),
                };
                item = created;
            }
            item.IsSelected = album.Id == selectedId;
            Items.Add(item);
            _ = LoadCover(item);
        }
        OnPropertyChanged(nameof(Total));
        OnPropertyChanged(nameof(HasAlbums));
        OnPropertyChanged(nameof(ShowSearch));
        OnPropertyChanged(nameof(NoMatches));
    }

    static async Task LoadCover(SmartAlbumItem item)
    {
        if (item.Album.CoverFileId is not { } coverId || (item.Album.Count ?? 1) == 0) return;
        item.Cover = await ThumbnailLoader.Instance.LoadAsync(coverId);
    }

    async Task RefreshCounts()
    {
        int request = ++_countRequest;
        var albums = State.SmartAlbums.Where(a => a.Query.Rules.Count > 0).ToList();
        if (albums.Count == 0) return;
        var s = Settings.Settings;
        var counts = await Task.Run(() => albums.Select(album =>
        {
            try
            {
                var p = new SmartQueryParams
                {
                    Version = album.Query.Version,
                    Match = album.Query.Match == "any" ? "any" : "all",
                    Rules = album.Query.Rules.Select(r => new SmartRule { Id = r.Id, Field = r.Field, Operator = r.Operator, Value = r.Value?.DeepClone() }).ToList(),
                    SortType = album.Sort.Type,
                    SortOrder = album.Sort.Order,
                    FolderSort = s.FolderSort,
                    CalendarSort = s.CalendarSort,
                    CategorySort = s.CategorySort,
                };
                return (album.Id, AFile.GetSmartQueryCountAndSum(p).Count);
            }
            catch { return (album.Id, 0L); }
        }).ToList());
        if (request != _countRequest) return;
        foreach (var (id, count) in counts)
        {
            if (State.SmartAlbums.FirstOrDefault(a => a.Id == id) is { } album) album.Count = count;
            if (Items.FirstOrDefault(i => i.Album.Id == id) is { } item) item.Count = count;
        }
        LibrarySession.Current.Save();
    }

    void Select(SmartAlbumItem item)
    {
        State.SmartAlbum.Type = "custom";
        State.SmartAlbum.Id = JsonValue.Create(item.Album.Id);
        foreach (var i in Items) i.IsSelected = i == item;
        Activate(new CountRequest("smart-album", item.Album.Id));
    }

    List<MenuSpec> ItemMenu(SmartAlbumItem item)
    {
        int index = State.SmartAlbums.IndexOf(item.Album);
        return
        [
            new(L.Get("album.smart_edit.title_edit"), () => _ = Edit(item.Album)) { Icon = "edit" },
            new(L.Get("album.smart_edit.reorder"))
            {
                Icon = "order",
                Children =
                [
                    new MenuSpec(L.Get("menu.album.move_up"), () => Move(item.Album, -1)) { Icon = "arrow-up", Disabled = index <= 0 },
                    new MenuSpec(L.Get("menu.album.move_down"), () => Move(item.Album, 1)) { Icon = "arrow-down", Disabled = index >= State.SmartAlbums.Count - 1 },
                ],
            },
            MenuSpec.Separator,
            new(L.Get("album.smart_edit.delete"), () => _ = Delete(item.Album)) { Icon = "trash", Danger = true },
        ];
    }

    void Move(CustomSmartAlbumState album, int delta)
    {
        var list = State.SmartAlbums;
        int index = list.IndexOf(album);
        int target = index + delta;
        if (index < 0 || target < 0 || target >= list.Count) return;
        list.RemoveAt(index);
        list.Insert(target, album);
        LibrarySession.Current.Save();
        Rebuild();
    }

    [RelayCommand]
    async Task Add() => await Edit(null);

    async Task Edit(CustomSmartAlbumState? album)
    {
        var result = await Dialogs.Show(new SmartAlbumEditDialog(album)) as CustomSmartAlbumState;
        if (result is null) return;
        var list = State.SmartAlbums;
        int index = list.FindIndex(a => a.Id == result.Id);
        if (index >= 0) list[index] = result;
        else list.Add(result);
        State.SmartAlbum.Type = "custom";
        State.SmartAlbum.Id = JsonValue.Create(result.Id);
        Rebuild();
        _ = RefreshCounts();
        Activate(new CountRequest("smart-album", result.Id));
    }

    async Task Delete(CustomSmartAlbumState album)
    {
        bool ok = await Dialogs.Confirm(L.Get("album.smart_edit.delete"), L.T("album.smart_edit.delete_message", ("name", album.Name)),
            L.Get("album.smart_edit.delete"), warning: true);
        if (!ok) return;
        State.SmartAlbums.RemoveAll(a => a.Id == album.Id);
        if (State.SmartAlbum.Type == "custom" && State.SmartAlbum.Id?.ToString() == album.Id)
        {
            State.SmartAlbum.Type = "system";
            State.SmartAlbum.Id = null;
        }
        Rebuild();
        Activate();
    }

    [RelayCommand]
    void ClearSearch() => Search = "";
}
