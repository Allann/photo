using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Models;
using Photo.Desktop.Services;

namespace Photo.Desktop.ViewModels;

/// <summary>Context menu entries for files (fileMenu.ts).</summary>
public static class FileMenu
{
    static Loc L => Loc.Instance;

    static MenuSpec ExternalAppMenu(ContentViewModel vm, string? kind, Func<string, Task> run)
    {
        var settings = UiSettings.Instance;
        var apps = kind is null ? [] : settings.ExternalAppsFor(kind);
        var defaultApp = kind is null ? null : settings.DefaultExternalApp(kind);
        var children = new List<MenuSpec>();
        foreach (var app in apps)
            children.Add(new MenuSpec(string.IsNullOrEmpty(app.Name) ? app.Path : app.Name, () => _ = run($"open-external-app:{app.Id}"))
            {
                Shortcut = app.Id == defaultApp?.Id ? Shortcuts.Label("file.openExternalApp") : null,
            });
        if (apps.Count > 0) children.Add(MenuSpec.Separator);
        children.Add(new MenuSpec(L.Has("menu.file.manage_app") ? L.Get("menu.file.manage_app") : "Manage app...", () => _ = run("manage-external-apps")));
        return new MenuSpec(L.Has("menu.file.open_in_app") ? L.Get("menu.file.open_in_app") : "Open in external app...") { Icon = "external", Children = children };
    }

    /// <summary>Share to Community, and Remove from Community for files that are Shared (and not mid-upload).</summary>
    static IEnumerable<MenuSpec> CommunityItems(ContentViewModel vm, IEnumerable<FileId> fileIds, bool anyImage, int index) =>
    [
        new MenuSpec(L.Get("community.share"), () => _ = vm.ShareToCommunityAt(index)) { Icon = "cloud", Disabled = !anyImage },
        new MenuSpec(L.Get("community.remove"), () => _ = vm.RemoveFromCommunityAt(index))
        {
            Icon = "cloud",
            Danger = true,
            Hidden = Community.ShareQueue.RemovableShares(fileIds).Count == 0,
        },
    ];

    /// <summary>Menu for multi-select mode (acts on the whole selection).</summary>
    public static List<MenuSpec> Selection(ContentViewModel vm)
    {
        var items = vm.LoadedSelectedItems();
        var kind = SelectionKind(items);
        Task Run(string a) => vm.RunAction(a, -1);
        return
        [
            CompareItem(vm.SelectedCount, kind, Run),
            ExternalAppMenu(vm, kind, Run),
            MenuSpec.Separator,
            .. CommunityItems(vm, items.Select(i => i.Id), items.Any(i => i.IsImage), -1),
        ];
    }

    /// <summary>"image" or "video" when the selection is all one kind; null when mixed (or neither).</summary>
    internal static string? SelectionKind(IReadOnlyCollection<FileItem> items)
    {
        bool anyVideo = items.Any(i => i.IsVideo), anyImage = items.Any(i => i.IsImage);
        if (anyVideo == anyImage) return null;
        return anyImage ? "image" : "video";
    }

    /// <summary>Compare needs two or more images; three or more show as a grid.</summary>
    static MenuSpec CompareItem(long count, string? kind, Func<string, Task> run) =>
        new(L.Get("menu.file.compare_selected_images"), () => _ = run("compare-selected-images"))
        {
            Icon = count >= 3 ? "layout-split-4" : "layout-split",
            Disabled = kind != "image" || count < 2,
        };

    /// <summary>Menu for one focused file.</summary>
    public static List<MenuSpec> Single(ContentViewModel vm, FileItem file, int index)
    {
        var m = new SingleFile(vm, file, index);
        return
        [
            .. OpenItems(m),
            MenuSpec.Separator,
            .. MetaItems(m),
            MenuSpec.Separator,
            .. FileItems(m),
            MenuSpec.Separator,
            .. SearchItems(m),
            MenuSpec.Separator,
            .. InfoItems(m),
            MenuSpec.Separator,
            m.Act("menu.file.delete", "trash", "trash", "file.trash") with { Danger = true },
        ];
    }

    /// <summary>The file a menu is for, and how its entries run their action on it.</summary>
    sealed record SingleFile(ContentViewModel Vm, FileItem File, int Index)
    {
        public bool IsImage => File.IsImage;
        public Task Run(string action) => Vm.RunAction(action, Index);

        public MenuSpec Act(string key, string action, string? icon = null, string? shortcut = null, bool disabled = false) =>
            new(L.Get(key), () => _ = Run(action)) { Icon = icon, Shortcut = shortcut is null ? null : Shortcuts.Label(shortcut), Disabled = disabled };
    }

    static IEnumerable<MenuSpec> OpenItems(SingleFile m) =>
    [
        m.Act("menu.file.view_in_new_window", "open", "monitor", "file.openNewWindow"),
        ExternalAppMenu(m.Vm, m.File.IsVideo ? "video" : "image", m.Run) with { Hidden = !m.IsImage && !m.File.IsVideo },
        m.Act("menu.file.edit_image", "edit", "image-edit", "file.editImage", !m.IsImage),
        m.Act("menu.file.print", "print", "print", null, !m.IsImage),
    ];

    static IEnumerable<MenuSpec> MetaItems(SingleFile m) =>
    [
        FavoriteItem(m),
        RatingMenu(m, m.File.File.Rating ?? 0),
        CullingMenu(m, m.File.File.CullingFlag ?? 0),
        m.Act("menu.meta.tag", "tag", "tag", "meta.tag"),
        m.Act("menu.meta.collection", "add-to-collection", "bookmark", "meta.collection"),
        m.Act("menu.meta.comment", "comment", "comment", "meta.comment"),
        .. CommunityItems(m.Vm, [m.File.Id], m.IsImage, m.Index),
        m.Act("menu.meta.rotate", "rotate", "rotate-right", "meta.rotate"),
    ];

    static MenuSpec FavoriteItem(SingleFile m)
    {
        var favorite = m.File.File.IsFavorite == true;
        return new MenuSpec(L.Get(favorite ? "menu.meta.unfavorite" : "menu.meta.favorite"), () => _ = m.Run("favorite"))
        {
            Icon = favorite ? "heart-fill" : "heart",
            Shortcut = Shortcuts.Label("meta.favorite"),
        };
    }

    static MenuSpec RatingMenu(SingleFile m, int rating)
    {
        string Star(int stars) => rating == stars ? "star-filled" : "star";
        return new MenuSpec(L.Get("rating.title"))
        {
            Icon = rating > 0 ? "star-filled" : "star",
            Children =
            [
                m.Act("rating.clear_rating", "rating-0", "star", "meta.rating.clear"),
                MenuSpec.Separator,
                m.Act("rating.five_stars", "rating-5", Star(5), "meta.rating.five"),
                m.Act("rating.four_stars", "rating-4", Star(4), "meta.rating.four"),
                m.Act("rating.three_stars", "rating-3", Star(3), "meta.rating.three"),
                m.Act("rating.two_stars", "rating-2", Star(2), "meta.rating.two"),
                m.Act("rating.one_star", "rating-1", Star(1), "meta.rating.one"),
            ],
        };
    }

    static MenuSpec CullingMenu(SingleFile m, int culling) => new(L.Get("culling.title"))
    {
        Icon = culling switch { 1 => "flag-fill", 2 => "flag-off", _ => "flag" },
        Children =
        [
            m.Act("culling.picks", "culling-pick", "flag-fill", "meta.culling.pick"),
            m.Act("culling.rejected", "culling-reject", "flag-off", "meta.culling.reject"),
            m.Act("culling.unreviewed", "culling-unreviewed", "flag", "meta.culling.unreviewed"),
        ],
    };

    static IEnumerable<MenuSpec> FileItems(SingleFile m) =>
    [
        m.Act("menu.file.rename", "rename", "rename", "file.rename"),
        m.Act("menu.file.copy", "copy", "copy", "file.copy"),
        new MenuSpec(L.Get("menu.file.move_copy"))
        {
            Children =
            [
                m.Act("menu.file.move_within_library", "move-within-library", "file-arrow-right", "file.moveTo"),
                m.Act("menu.file.move_to_folder", "move-to-folder", null, "file.moveToFolder"),
                m.Act("menu.file.copy_to_folder", "copy-to-folder"),
            ],
        },
        m.Act(OperatingSystem.IsMacOS() ? "menu.file.reveal_in_finder" : "menu.file.reveal_in_file_explorer", "reveal", null, "file.reveal"),
    ];

    static IEnumerable<MenuSpec> SearchItems(SingleFile m) =>
    [
        m.Act("menu.file.find_similar_images", "search-similar", "photo-search", "file.searchSimilar", !m.IsImage),
        m.Act("menu.file.find_person_images", "find-person", "user-search", null, !m.IsImage) with { Hidden = !UiSettings.Instance.Settings.Face.Enabled },
    ];

    static IEnumerable<MenuSpec> InfoItems(SingleFile m)
    {
        bool cover = CanSetCover(m.File), wallpaper = CanSetWallpaper(m.File);
        return
        [
            m.Act("menu.file.refresh_file_info", "refresh-file-info", "refresh"),
            new MenuSpec(L.Get("menu.file.set_as"))
            {
                Hidden = !cover && !wallpaper,
                Children =
                [
                    m.Act("menu.file.set_album_cover", "set-album-cover") with { Hidden = !cover },
                    m.Act("menu.file.set_desktop_wallpaper", "set-desktop-wallpaper") with { Hidden = !wallpaper },
                ],
            },
        ];
    }

    static bool CanSetCover(FileItem file) =>
        CoverAllowed(
            browsingAlbums: UiSettings.Instance.Main.SidebarIndex == Sidebar.Album,
            inCollection: LibrarySession.Current.ActivePane == "collection",
            isImage: file.IsImage,
            hasAlbum: (LibrarySession.Current.State.Album.Id ?? file.File.AlbumId) is not null);

    /// <summary>An image in an album, while browsing albums (not a collection).</summary>
    internal static bool CoverAllowed(bool browsingAlbums, bool inCollection, bool isImage, bool hasAlbum) =>
        browsingAlbums && !inCollection && isImage && hasAlbum;

    /// <summary>A JPEG, or a RAW whose paired JPEG can stand in.</summary>
    internal static bool CanSetWallpaper(FileItem file) =>
        file.FileType == 1 || (file.FileType == 3 && file.File.MediaSubtype == "raw_jpeg_pair" && !string.IsNullOrEmpty(file.File.LivePhotoVideoPath));
}
