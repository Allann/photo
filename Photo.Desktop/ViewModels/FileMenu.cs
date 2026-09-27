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

    /// <summary>Menu for multi-select mode (acts on the whole selection).</summary>
    public static List<MenuSpec> Selection(ContentViewModel vm)
    {
        var items = vm.LoadedSelectedItems();
        bool anyVideo = items.Any(i => i.IsVideo), anyImage = items.Any(i => i.IsImage);
        string? kind = anyVideo && !anyImage ? "video" : anyImage && !anyVideo ? "image" : null;
        long count = vm.SelectedCount;
        Task Run(string a) => vm.RunAction(a, -1);
        return
        [
            new MenuSpec(L.Get("menu.file.compare_selected_images"), () => _ = Run("compare-selected-images"))
            {
                Icon = count >= 3 ? "layout-split-4" : "layout-split",
                Disabled = kind != "image" || count < 2,
            },
            ExternalAppMenu(vm, kind, Run),
        ];
    }

    /// <summary>Menu for one focused file.</summary>
    public static List<MenuSpec> Single(ContentViewModel vm, FileItem file, int index)
    {
        var s = UiSettings.Instance;
        var state = LibrarySession.Current.State;
        bool isImage = file.IsImage, isVideo = file.IsVideo;
        var albumId = state.Album.Id ?? file.File.AlbumId;
        bool canSetCover = s.Main.SidebarIndex == Sidebar.Album && LibrarySession.Current.ActivePane != "collection" && isImage && albumId is not null;
        bool canSetWallpaper = file.FileType == 1 || (file.FileType == 3 && file.File.MediaSubtype == "raw_jpeg_pair" && !string.IsNullOrEmpty(file.File.LivePhotoVideoPath));
        int rating = file.File.Rating ?? 0;
        int culling = file.File.CullingFlag ?? 0;
        Task Run(string a) => vm.RunAction(a, index);
        MenuSpec Act(string key, string action, string? icon = null, string? shortcut = null, bool disabled = false) =>
            new(L.Get(key), () => _ = Run(action)) { Icon = icon, Shortcut = shortcut is null ? null : Shortcuts.Label(shortcut), Disabled = disabled };

        var menu = new List<MenuSpec>
        {
            Act("menu.file.view_in_new_window", "open", "monitor", "file.openNewWindow"),
            ExternalAppMenu(vm, isVideo ? "video" : "image", Run) with { Hidden = !isImage && !isVideo },
            Act("menu.file.edit_image", "edit", "image-edit", "file.editImage", !isImage),
            Act("menu.file.print", "print", "print", null, !isImage),
            MenuSpec.Separator,
            new MenuSpec(L.Get(file.File.IsFavorite == true ? "menu.meta.unfavorite" : "menu.meta.favorite"), () => _ = Run("favorite"))
            {
                Icon = file.File.IsFavorite == true ? "heart-fill" : "heart",
                Shortcut = Shortcuts.Label("meta.favorite"),
            },
            new MenuSpec(L.Get("rating.title"))
            {
                Icon = rating > 0 ? "star-filled" : "star",
                Children =
                [
                    Act("rating.clear_rating", "rating-0", "star", "meta.rating.clear"),
                    MenuSpec.Separator,
                    Act("rating.five_stars", "rating-5", rating == 5 ? "star-filled" : "star", "meta.rating.five"),
                    Act("rating.four_stars", "rating-4", rating == 4 ? "star-filled" : "star", "meta.rating.four"),
                    Act("rating.three_stars", "rating-3", rating == 3 ? "star-filled" : "star", "meta.rating.three"),
                    Act("rating.two_stars", "rating-2", rating == 2 ? "star-filled" : "star", "meta.rating.two"),
                    Act("rating.one_star", "rating-1", rating == 1 ? "star-filled" : "star", "meta.rating.one"),
                ],
            },
            new MenuSpec(L.Get("culling.title"))
            {
                Icon = culling == 1 ? "flag-fill" : culling == 2 ? "flag-off" : "flag",
                Children =
                [
                    Act("culling.picks", "culling-pick", "flag-fill", "meta.culling.pick"),
                    Act("culling.rejected", "culling-reject", "flag-off", "meta.culling.reject"),
                    Act("culling.unreviewed", "culling-unreviewed", "flag", "meta.culling.unreviewed"),
                ],
            },
            Act("menu.meta.tag", "tag", "tag", "meta.tag"),
            Act("menu.meta.collection", "add-to-collection", "bookmark", "meta.collection"),
            Act("menu.meta.comment", "comment", "comment", "meta.comment"),
            Act("menu.meta.rotate", "rotate", "rotate-right", "meta.rotate"),
            MenuSpec.Separator,
            Act("menu.file.rename", "rename", "rename", "file.rename"),
            Act("menu.file.copy", "copy", "copy", "file.copy"),
            new MenuSpec(L.Get("menu.file.move_copy"))
            {
                Children =
                [
                    Act("menu.file.move_within_library", "move-within-library", "file-arrow-right", "file.moveTo"),
                    Act("menu.file.move_to_folder", "move-to-folder", null, "file.moveToFolder"),
                    Act("menu.file.copy_to_folder", "copy-to-folder"),
                ],
            },
            Act(OperatingSystem.IsMacOS() ? "menu.file.reveal_in_finder" : "menu.file.reveal_in_file_explorer", "reveal", null, "file.reveal"),
            MenuSpec.Separator,
            Act("menu.file.find_similar_images", "search-similar", "photo-search", "file.searchSimilar", !isImage),
            Act("menu.file.find_person_images", "find-person", "user-search", null, !isImage) with { Hidden = !s.Settings.Face.Enabled },
            MenuSpec.Separator,
            Act("menu.file.refresh_file_info", "refresh-file-info", "refresh"),
            new MenuSpec(L.Get("menu.file.set_as"))
            {
                Hidden = !canSetCover && !canSetWallpaper,
                Children =
                [
                    Act("menu.file.set_album_cover", "set-album-cover") with { Hidden = !canSetCover },
                    Act("menu.file.set_desktop_wallpaper", "set-desktop-wallpaper") with { Hidden = !canSetWallpaper },
                ],
            },
        };
        menu.Add(MenuSpec.Separator);
        menu.Add(Act("menu.file.delete", "trash", "trash", "file.trash") with { Danger = true });
        return menu;
    }
}
