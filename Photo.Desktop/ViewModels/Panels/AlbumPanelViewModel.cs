using CommunityToolkit.Mvvm.Input;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;
using Photo.Desktop.Views.Dialogs;

namespace Photo.Desktop.ViewModels.Panels;

/// <summary>Albums panel (AlbumList.vue + AlbumFolder.vue in the main sidebar).</summary>
public sealed partial class AlbumPanelViewModel : PanelViewModel
{
    readonly ContentViewModel _content;
    bool _loaded;

    public AlbumTreeViewModel Tree { get; } = new(AlbumTreeMode.Main);

    public AlbumPanelViewModel(ContentViewModel content)
    {
        _content = content;
        Tree.AlbumMenu = AlbumMenu;
        Tree.FolderMenu = FolderMenu;
        Tree.Albums.CollectionChanged += (_, _) => OnPropertyChanged(nameof(Header));
        On("add-album-requested", _ => _ = AddAlbum());
        On("edit-album-requested", payload => { if (payload is AlbumId id) _ = EditAlbum(id); });
        On("paste-clipboard-to-folder", _ => { });
    }

    public string Header => Tree.Albums.Count > 0 ? $"{L.Get("album.album_list")} ({Fmt.Number(Tree.Albums.Count)})" : L.Get("album.album_list");

    public override void OnActivated()
    {
        if (!_loaded)
        {
            _loaded = true;
            _ = Tree.Load();
        }
        else
        {
            _ = Tree.RefreshCounts();
            Tree.UpdateSelection();
        }
    }

    public override void Dispose()
    {
        Tree.Dispose();
        base.Dispose();
    }

    // ---------------------------------------------------------------------------------
    // Albums
    // ---------------------------------------------------------------------------------

    [RelayCommand]
    public async Task AddAlbum()
    {
        var folder = await Dialogs.PickFolder(L.Get("album.edit.select_folder"));
        if (folder is null) return;
        await ShowAlbumEdit(null, folder);
    }

    public async Task EditAlbum(AlbumId albumId) => await ShowAlbumEdit(albumId, "");

    /// <summary>Edit an album, or add a new one when <paramref name="albumId"/> is null.</summary>
    async Task ShowAlbumEdit(AlbumId? albumId, string folder)
    {
        if (await Dialogs.Show(new AlbumEditDialog(albumId, folder)) is not AlbumEditResult result) return;
        try
        {
            if (result.IsNew)
            {
                var album = await Task.Run(() => LibraryOperations.AddAlbum(result.FolderPath, result.Name, result.Description,
                    result.FileTypes, result.SmallImageFilter, result.ExcludedFolders));
                Settings.LeftPanel.Show = true;
                Tree.Add(album);
                if (Tree.Albums.LastOrDefault() is { } node) node.ClickCommand.Execute(null);
                AppEvents.Publish("albums-refreshed", new AlbumsRefreshed([], false));
                AppEvents.Publish("library-counts-changed");
                if (album.Id is { } id) IndexingService.Instance.Enqueue(id);
            }
            else if (albumId is { } editedId)
            {
                var current = Tree.Albums.FirstOrDefault(a => a.Id == editedId)?.Album;
                bool scopeChanged = current is not null && (current.FileTypes != result.FileTypes || current.SmallImageFilter != result.SmallImageFilter
                                                            || !current.ExcludedFolders.OrderBy(x => x).SequenceEqual(result.ExcludedFolders));
                if (scopeChanged) IndexingService.Instance.Cancel(editedId);
                await LibraryOperations.EditAlbum(editedId, result.Name, result.Description, result.FileTypes, result.SmallImageFilter, result.ExcludedFolders);
                var updated = await Task.Run(() => LibraryOperations.GetAlbum(editedId));
                AppEvents.Publish("albums-refreshed", new AlbumsRefreshed([updated], result.FiltersChanged));
                AppEvents.Publish("album-updated", (editedId, result.Name, result.FiltersChanged));
                if (result.FiltersChanged)
                {
                    AppEvents.Publish("library-counts-changed");
                    Nav.Activate(force: true);
                }
                if (scopeChanged) IndexingService.Instance.Enqueue(editedId);
            }
        }
        catch (Exception e)
        {
            Log.Error($"Saving album failed: {e.Message}");
            Toast.Error(L.Get("album.edit.save_failed"));
        }
    }

    async Task<IReadOnlyList<MenuSpec>> AlbumMenu(AlbumNode album)
    {
        bool accessible = await Task.Run(() => { try { return LibraryOperations.CheckAlbumAccessibility(album.Id); } catch { return false; } });
        album.IsAccessible = accessible;
        bool queued = IndexingService.Instance.QueueIndex(album.Id) >= 0;
        int index = Tree.Albums.IndexOf(album);
        return
        [
            new(L.Get("menu.album.edit"), () => _ = EditAlbum(album.Id)) { Icon = "edit" },
            MenuSpec.Separator,
            new($"{L.Get("import_organize.import")}…", () => _ = ImportInto(album)) { Icon = "download", Disabled = !accessible },
            new(L.Get(queued ? "menu.album.pause_scan" : "menu.album.scan"), () => album.ScanClickCommand.Execute(null))
            {
                Icon = queued ? "update-off" : "update",
                Disabled = !accessible && !queued,
            },
            new(L.Get("menu.album.reorder"))
            {
                Icon = "order",
                Children =
                [
                    new MenuSpec(L.Get("menu.album.move_up"), () => _ = MoveAlbum(album, -1)) { Icon = "arrow-up", Disabled = index <= 0 },
                    new MenuSpec(L.Get("menu.album.move_down"), () => _ = MoveAlbum(album, 1)) { Icon = "arrow-down", Disabled = index >= Tree.Albums.Count - 1 },
                ],
            },
            MenuSpec.Separator,
            new(L.Get("menu.album.remove"), () => _ = RemoveAlbum(album)) { Icon = "minus", Danger = true },
        ];
    }

    async Task MoveAlbum(AlbumNode album, int delta)
    {
        int index = Tree.Albums.IndexOf(album);
        int target = index + delta;
        if (index < 0 || target < 0 || target >= Tree.Albums.Count) return;
        Tree.Albums.Move(index, target);
        var order = Tree.Albums.Select((a, i) => new AlbumDisplayOrder { Id = a.Id, DisplayOrder = i }).ToList();
        try { await Task.Run(() => Album.ReorderDisplayOrder(order)); }
        catch (Exception e)
        {
            Log.Error($"Failed to reorder albums: {e.Message}");
            await Tree.Load();
            return;
        }
        await Tree.Load();
    }

    async Task RemoveAlbum(AlbumNode album)
    {
        bool ok = await Dialogs.Confirm(L.Get("msgbox.remove_album.title"), L.T("msgbox.remove_album.content", ("album", album.Name)),
            L.Get("msgbox.remove_album.ok"), warning: true);
        if (!ok) return;
        int index = Tree.Albums.IndexOf(album);
        if (IndexingService.Instance.GetState(album.Id) == AlbumScanState.Scanning) IndexingService.Instance.Cancel(album.Id);
        try { await LibraryOperations.RemoveAlbum(album.Id); }
        catch (Exception e)
        {
            Log.Error($"Failed to remove album: {e.Message}");
            return;
        }
        IndexingService.Instance.Forget(album.Id);
        Tree.Remove(album.Id);
        AppEvents.Publish("albums-refreshed", new AlbumsRefreshed([], false));
        AppEvents.Publish("library-counts-changed");
        var next = index > 0 ? Tree.Albums.ElementAtOrDefault(index - 1) : Tree.Albums.FirstOrDefault();
        if (next is not null) next.ClickCommand.Execute(null);
        else
        {
            State.Album.Id = null;
            State.Album.FolderId = null;
            State.Album.FolderPath = "";
            State.Album.Selected = false;
            Activate();
        }
    }

    async Task ImportInto(AlbumNode album)
    {
        var result = await Dialogs.Show(new ImportOrganizeDialog(album.Album)) as ImportOrganizeResult;
        _ = result;
        var updated = await Task.Run(() => { try { return Album.RecountAlbum(album.Id); } catch { return null; } });
        if (updated is not null) AppEvents.Publish("albums-refreshed", new AlbumsRefreshed([updated], true));
        Nav.Activate(force: true);
    }

    // ---------------------------------------------------------------------------------
    // Folders
    // ---------------------------------------------------------------------------------

    async Task<IReadOnlyList<MenuSpec>> FolderMenu(FolderNode folder)
    {
        if (!folder.IsSelected) await Tree.ClickFolder(folder);
        bool isRoot = folder.IsRoot;
        bool canPaste = await Task.Run(FileOperations.HasImportableClipboard);
        return
        [
            new(L.Get(folder.IsFavorite ? "menu.meta.unfavorite" : "menu.meta.favorite"), () => _ = ToggleFavorite(folder)) { Icon = folder.IsFavorite ? "heart-fill" : "heart" },
            MenuSpec.Separator,
            new(L.Get("menu.file.new_folder"), () => _ = NewFolder(folder)) { Icon = "folder-plus" },
            new(L.Get("menu.file.rename"), () => _ = RenameFolder(folder)) { Icon = "rename" },
            new(L.Get("menu.file.paste"), () => _ = PasteInto(folder)) { Icon = "clipboard", Shortcut = Shortcuts.Label("file.paste"), Disabled = !canPaste },
            new(L.Get("menu.file.move_copy"))
            {
                Disabled = isRoot,
                Children =
                [
                    new MenuSpec(L.Get("menu.file.move_within_library"), () => _ = MoveFolderWithin(folder)) { Icon = "folder-arrow-right", Disabled = isRoot },
                    new MenuSpec(L.Get("menu.file.move_to_folder"), () => _ = MoveFolderTo(folder)) { Disabled = isRoot },
                    new MenuSpec(L.Get("menu.file.copy_to_folder"), () => _ = CopyFolderTo(folder)) { Disabled = isRoot },
                ],
            },
            new(L.Get(OperatingSystem.IsMacOS() ? "menu.file.reveal_in_finder" : "menu.file.reveal_in_file_explorer"), () => Utils.RevealPath(folder.Path)),
            MenuSpec.Separator,
            new(L.Get("menu.album.refresh_subfolders"), () => _ = RefreshSubfolders(folder)) { Icon = "refresh" },
            new(L.Get(folder.IsExcluded ? "menu.album.include_in_search" : "menu.album.exclude_from_search"), () => _ = ToggleExcluded(folder))
            {
                Icon = folder.IsExcluded ? "folder" : "folder-off",
            },
            MenuSpec.Separator,
            new(L.Get("menu.album.delete_folder"), () => _ = DeleteFolder(folder)) { Icon = "trash", Disabled = isRoot, Danger = true },
        ];
    }

    async Task ToggleFavorite(FolderNode folder)
    {
        var albumId = folder.Album.Id;
        var path = folder.Path;
        bool next = !folder.IsFavorite;
        try
        {
            await Task.Run(() =>
            {
                var persisted = FileOperations.SelectFolder(albumId, path);
                if (persisted.Id is { } id) AFolder.UpdateColumn(id, "is_favorite", next);
            });
            folder.IsFavorite = next;
            Tree.InvalidateFolderCache();
        }
        catch (Exception e) { Log.Error($"Failed to toggle folder favorite: {e.Message}"); }
    }

    async Task NewFolder(FolderNode parent)
    {
        var baseName = L.Get("msgbox.new_folder.title");
        var existing = await Task.Run(() => { try { return LibraryOperations.ListSubfolderNames(parent.Path); } catch { return []; } });
        var names = existing.Select(n => n.ToLowerInvariant()).ToHashSet();
        var name = baseName;
        for (int i = 1; names.Contains(name.ToLowerInvariant()); i++) name = $"{baseName} {i}";
        var input = await Dialogs.Prompt(L.Get("msgbox.new_folder.title"), name, null, validateFileName: true);
        if (string.IsNullOrWhiteSpace(input)) return;
        var created = await Task.Run(() => { try { return Utils.CreateNewFolder(Utils.GetFilePath(parent.Path, input.Trim())); } catch { return null; } });
        if (created is null)
        {
            Toast.Error(L.Get("msgbox.new_folder.error"));
            return;
        }
        await Tree.RefreshFolder(parent);
        if (parent.Children?.FirstOrDefault(c => c.Path == created) is { } node) await Tree.ClickFolder(node);
        Tree.InvalidateFolderCache();
    }

    async Task RenameFolder(FolderNode folder)
    {
        var name = await Dialogs.Prompt(L.Get("menu.file.rename"), folder.Name, null, L.Get("msgbox.rename_file.ok"), validateFileName: true);
        if (string.IsNullOrWhiteSpace(name) || name == folder.Name) return;
        var oldPath = folder.Path;
        var newPath = await Task.Run(() => { try { return FileOperations.RenameFolder(oldPath, name.Trim()); } catch { return null; } });
        if (newPath is null)
        {
            Toast.Error(L.Get("msgbox.rename_file.error"));
            return;
        }
        folder.UpdatePath(oldPath, newPath);
        if (folder.IsRoot) folder.Album.Album.Path = newPath;
        if (State.Album.FolderPath == oldPath) State.Album.FolderPath = newPath;
        else if (State.Album.FolderPath?.StartsWith(oldPath + Fmt.Separator, StringComparison.Ordinal) == true)
            State.Album.FolderPath = newPath + State.Album.FolderPath[oldPath.Length..];
        Tree.InvalidateFolderCache();
        Nav.Activate(force: true);
    }

    async Task PasteInto(FolderNode folder)
    {
        var albumId = folder.Album.Id;
        var path = folder.Path;
        try
        {
            var files = await Task.Run(() =>
            {
                var target = FileOperations.SelectFolder(albumId, path);
                return FileOperations.ImportClipboard(target.Id ?? throw new PhotoLibraryException("The import folder is not indexed yet."), path);
            });
            if (files.Count > 0)
            {
                Toast.Success(L.T("msgbox.drop_import.success", ("count", files.Count)));
                var updated = await Task.Run(() => { try { return Album.RecountAlbum(albumId); } catch { return null; } });
                if (updated is not null) AppEvents.Publish("albums-refreshed", new AlbumsRefreshed([updated], false));
                Nav.Activate(force: true);
            }
        }
        catch (Exception e)
        {
            Log.Error($"Paste failed: {e.Message}");
            Toast.Warning(L.Get("msgbox.drop_import.no_files"));
        }
    }

    async Task RefreshSubfolders(FolderNode folder)
    {
        var albumId = folder.Album.Id;
        var path = folder.Path;
        try
        {
            var migrations = await Task.Run(() => Utils.RefreshAlbumSubfolders(albumId, path));
            if (migrations.Count > 0) AppEvents.Publish("album-folder-paths-migrated", migrations);
            await Tree.RefreshFolder(folder);
            Toast.Success(L.Get("tooltip.refresh_subfolders.success"));
        }
        catch (Exception e)
        {
            Log.Error($"Failed to refresh subfolders: {e.Message}");
            Toast.Error(L.Get("tooltip.refresh_subfolders.failed"));
        }
    }

    async Task ToggleExcluded(FolderNode folder)
    {
        var albumId = folder.Album.Id;
        var path = folder.Path;
        bool next = !folder.IsExcluded;
        try
        {
            await Task.Run(() => FileOperations.SetFolderSearchExcluded(albumId, path, next));
            folder.IsExcluded = next;
            Tree.RebuildFolders(folder.Album);
            var album = await Task.Run(() => { try { return Album.RecountAlbum(albumId); } catch { return null; } });
            if (album is not null) AppEvents.Publish("albums-refreshed", new AlbumsRefreshed([album], false));
            AppEvents.Publish("library-counts-changed");
            Nav.Activate(force: true);
        }
        catch (Exception e) { Log.Error($"Failed to toggle folder exclusion: {e.Message}"); }
    }

    async Task DeleteFolder(FolderNode folder)
    {
        var result = await Dialogs.MessageBox(new MessageBoxOptions
        {
            Title = L.Get("msgbox.move_to_trash.title"),
            Message = L.T("msgbox.move_to_trash.folder_content", ("folder", folder.Name)),
            OkText = L.Get("msgbox.move_to_trash.ok"),
            WarningOk = true,
            CheckboxText = L.Get("msgbox.permanent_delete.checkbox"),
        });
        if (!result.IsOk) return;
        await DeleteFolderCore(folder, result.Checked);
    }

    async Task DeleteFolderCore(FolderNode folder, bool permanently)
    {
        var path = folder.Path;
        int deleted;
        try { deleted = await Task.Run(() => permanently ? FileOperations.DeleteFolderPermanently(path) : FileOperations.DeleteFolder(path)); }
        catch
        {
            Toast.Error(L.Get(permanently ? "msgbox.permanent_delete.folder_error" : "msgbox.move_to_trash.folder_error"));
            return;
        }
        if (!permanently && deleted == 0)
        {
            bool retry = await Dialogs.Confirm(L.Get("msgbox.trash_failed.title"), L.T("msgbox.trash_failed.folder_content", ("folder", folder.Name)),
                L.Get("msgbox.trash_failed.ok"), warning: true);
            if (retry) await DeleteFolderCore(folder, true);
            return;
        }
        Toast.Success(L.T(permanently ? "msgbox.permanent_delete.folder_success" : "msgbox.move_to_trash.folder_success", ("folder", folder.Name)));
        if (folder.Parent is { } parent)
        {
            parent.Children?.Remove(folder);
            parent.HasSubfolders = parent.Children?.Count > 0;
            await Tree.ClickFolder(parent);
            Tree.RebuildFolders(folder.Album);
        }
        Tree.InvalidateFolderCache();
        var updated = await Task.Run(() => { try { return Album.RecountAlbum(folder.Album.Id); } catch { return null; } });
        if (updated is not null) AppEvents.Publish("albums-refreshed", new AlbumsRefreshed([updated], false));
        AppEvents.Publish("library-counts-changed");
    }

    async Task<string?> ResolveFolderConflict(FolderNode folder, string destPath, bool sameMeansSkip)
    {
        var destination = Path.Combine(destPath, folder.Name);
        bool same = Fmt.NormalizePathForCompare(folder.Path) == Fmt.NormalizePathForCompare(destination);
        if (sameMeansSkip && same)
        {
            Toast.Info(L.Get("msgbox.file_conflict.same_folder"));
            return null;
        }
        if (!Utils.PathExists(destination)) return "keep_both";
        var result = await Dialogs.Show(new FileConflictDialog(folder.Name, destPath, false, !same)) as FileConflictResult;
        return result is null || result.Policy == "skip" ? null : result.Policy;
    }

    async Task AfterFolderMoved(FolderNode folder, AlbumId oldAlbumId, AlbumId? destAlbumId, string? revealPath)
    {
        folder.Parent?.Children?.Remove(folder);
        if (folder.Parent is { } parent) parent.HasSubfolders = parent.Children?.Count > 0;
        Tree.RebuildFolders(folder.Album);
        Tree.InvalidateFolderCache();
        var ids = new AlbumId?[] { oldAlbumId, destAlbumId }.OfType<AlbumId>().Distinct().ToList();
        var albums = await Task.Run(() => ids.Select(id => { try { return Album.RecountAlbum(id); } catch { return null; } }).Where(a => a is not null).Cast<Album>().ToList());
        if (albums.Count > 0) AppEvents.Publish("albums-refreshed", new AlbumsRefreshed(albums, true));
        if (revealPath is not null) await Tree.RevealFolder(destAlbumId ?? oldAlbumId, revealPath);
        AppEvents.Publish("library-counts-changed");
        Nav.Activate(force: true);
    }

    async Task MoveFolderWithin(FolderNode folder)
    {
        var dest = await Dialogs.Show(new MoveToDialog(L.T("msgbox.move_to.title", ("source", Fmt.ShortenFilename(folder.Name, 32))))) as MoveToResult;
        if (dest is null) return;
        var oldPath = folder.Path;
        var oldAlbum = folder.Album.Id;
        try
        {
            var newPath = await Task.Run(() => FileOperations.MoveFolder(oldPath, dest.AlbumId, dest.FolderPath, "keep_both"));
            await AfterFolderMoved(folder, oldAlbum, dest.AlbumId, newPath);
        }
        catch (Exception e)
        {
            Log.Error($"Move folder failed: {e.Message}");
            Toast.Error(L.T("msgbox.move_to.error", ("source", folder.Name), ("dest", Fmt.FolderName(dest.FolderPath))));
        }
    }

    async Task MoveFolderTo(FolderNode folder)
    {
        var destPath = await Dialogs.PickFolder(L.Get("msgbox.move_to_folder.title"));
        if (destPath is null) return;
        var albums = await Task.Run(() => { try { return Album.GetAllAlbums(); } catch { return []; } });
        var destAlbum = albums.FirstOrDefault(a => Fmt.IsWithinRootPath(destPath, a.Path));
        var policy = await ResolveFolderConflict(folder, destPath, true);
        if (policy is null) return;
        if (destAlbum is null)
        {
            bool ok = await Dialogs.Confirm(L.Get("msgbox.move_to_folder.confirm_title"),
                L.T("msgbox.move_to_folder.warning", ("source", folder.Name), ("dest", destPath)), L.Get("msgbox.move_to_folder.ok"), warning: true);
            if (!ok) return;
        }
        var oldPath = folder.Path;
        var oldAlbum = folder.Album.Id;
        try
        {
            var newPath = await Task.Run(() => destAlbum?.Id is { } destId
                ? FileOperations.MoveFolder(oldPath, destId, destPath, policy)
                : FileOperations.MoveFolderOutsideLibrary(oldPath, destPath, policy));
            Toast.Success(L.T("msgbox.move_to_folder.success", ("source", folder.Name), ("dest", destPath)));
            await AfterFolderMoved(folder, oldAlbum, destAlbum?.Id, destAlbum is null ? Fmt.FolderPath(oldPath) : newPath);
        }
        catch (Exception e)
        {
            Log.Error($"Move folder failed: {e.Message}");
            Toast.Error(L.T("msgbox.move_to_folder.error", ("source", folder.Name), ("dest", destPath)));
        }
    }

    async Task CopyFolderTo(FolderNode folder)
    {
        var destPath = await Dialogs.PickFolder(L.Get("msgbox.copy_to_folder.title"));
        if (destPath is null) return;
        var policy = await ResolveFolderConflict(folder, destPath, false);
        if (policy is null) return;
        var albums = await Task.Run(() => { try { return Album.GetAllAlbums(); } catch { return []; } });
        var destAlbum = albums.FirstOrDefault(a => Fmt.IsWithinRootPath(destPath, a.Path));
        var source = folder.Path;
        try
        {
            await Task.Run(() => FileOperations.CopyFolder(source, destPath, destAlbum?.Id, policy));
            Toast.Success(L.T("msgbox.copy_to_folder.success", ("source", folder.Name), ("dest", destPath)));
            if (destAlbum?.Id is { } destId)
            {
                var updated = await Task.Run(() => { try { return Album.RecountAlbum(destId); } catch { return null; } });
                if (updated is not null) AppEvents.Publish("albums-refreshed", new AlbumsRefreshed([updated], true));
                IndexingService.Instance.Enqueue(destId);
                Nav.Activate(force: true);
            }
        }
        catch (Exception e)
        {
            Log.Error($"Copy folder failed: {e.Message}");
            Toast.Error(L.T("msgbox.copy_to_folder.error", ("source", folder.Name), ("dest", destPath)));
        }
    }
}
