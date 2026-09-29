using Avalonia.Threading;
using Photo.Desktop.Community;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Models;
using Photo.Desktop.Services;
using Photo.Desktop.Views.Dialogs;

namespace Photo.Desktop.ViewModels;

public sealed partial class ContentViewModel
{
    const int LargeBatchThreshold = 1000;
    const int ExternalOpenWarningThreshold = 100;

    /// <summary>Raised after a file's metadata changed so other views (viewer window, info panel) can sync.</summary>
    public event Action<FileItem>? FileMetaChanged;

    void MetaChanged(FileItem item)
    {
        item.Touch();
        FileMetaChanged?.Invoke(item);
        AppEvents.Publish("file-meta-changed", item.Id);
    }

    static async Task<bool> ConfirmLargeBatch(int count)
    {
        if (count <= LargeBatchThreshold) return true;
        return (await Dialogs.MessageBox(new MessageBoxOptions
        {
            Title = L.Get("info_panel.large_batch.title"),
            Message = L.T("info_panel.large_batch.content", ("count", Fmt.Number(count))),
            OkText = L.Get("info_panel.large_batch.ok"),
            WarningOk = true,
        })).IsOk;
    }

    /// <summary>Dispatch a context-menu / info-panel action by name (handleItemAction).</summary>
    public async Task RunAction(string action, int index)
    {
        if (IsSlideShow) return;
        if (index >= 0) SelectedIndex = index;
        if (action.StartsWith("rating-", StringComparison.Ordinal) && int.TryParse(action["rating-".Length..], out var rating))
        {
            await SetRating(rating);
            return;
        }
        if (action.StartsWith("culling-", StringComparison.Ordinal))
        {
            int flag = action switch { "culling-pick" => 1, "culling-reject" => 2, "culling-unreviewed" => 0, _ => -1 };
            if (flag >= 0) await SetCulling(flag);
            return;
        }
        if (action.StartsWith("open-external-app:", StringComparison.Ordinal))
        {
            await OpenInExternalApp(action["open-external-app:".Length..]);
            return;
        }
        switch (action)
        {
            case "open": OpenViewerRequested?.Invoke(SelectedIndex); break;
            case "edit": EditRequested?.Invoke(SelectedIndex); break;
            case "print": PrintRequested?.Invoke(SelectedIndex); break;
            case "manage-external-apps": ManageExternalAppsRequested?.Invoke(); break;
            case "open-external-app": await OpenInExternalApp(null); break;
            case "compare-selected-images":
            {
                var files = (await SelectedItemsForAction() ?? []).Where(f => f.IsImage).ToList();
                if (files.Count >= 2) CompareRequested?.Invoke(files);
                break;
            }
            case "copy": await CopyToClipboard(); break;
            case "rename": await Rename(); break;
            case "move-within-library": await MoveWithinLibrary(); break;
            case "move-to-folder": await MoveToFolder(); break;
            case "copy-to-folder": await CopyToFolder(); break;
            case "trash": await Trash(); break;
            case "remove-from-collection": await RemoveFromCurrentCollection(); break;
            case "reveal": if (SelectedFile?.FilePath is { } path) Utils.RevealPath(path); break;
            case "refresh-file-info": if (SelectedFile is { } file) await RefreshFile(file, true); break;
            case "favorite": await ToggleFavorite(); break;
            case "rotate": await Rotate(90); break;
            case "info": ToggleInfoPanel(); break;
            case "tag": await EditTags(); break;
            case "add-to-collection": await AddToCollection(); break;
            case "comment": await EditComment(); break;
            case "search-similar": if (SelectedFile is { } s) await EnterSimilarSearch(s); break;
            case "find-person": if (SelectedFile is { } p) await EnterPersonSearch(p); break;
            case "set-album-cover": await SetAlbumCover(); break;
            case "set-desktop-wallpaper": await SetWallpaper(); break;
        }
    }

    public event Action<int>? EditRequested;
    public event Action<int>? PrintRequested;
    public event Action? ManageExternalAppsRequested;
    public event Action<IReadOnlyList<FileItem>>? CompareRequested;
    /// <summary>Tag dialog request (file ids) → the view shows the dialog and reports back.</summary>
    public event Func<IReadOnlyList<FileId>, Task>? TagDialogRequested;
    public event Func<IReadOnlyList<FileId>, Task>? CollectionDialogRequested;
    /// <summary>Pick a destination inside the library; the argument is the dialog title.</summary>
    public event Func<string, Task<(AlbumId AlbumId, FolderId? FolderId, string FolderPath)?>>? MoveToDialogRequested;

    public void ToggleInfoPanel()
    {
        if (IsInfoPanelOpen) Settings.RightPanel.Show = false;
        else
        {
            if (SelectMode) SetSelectMode(false);
            Settings.RightPanel.Mode = "info";
            Settings.RightPanel.Show = true;
        }
        OnPropertyChanged(nameof(RightPanelContent));
        OnPropertyChanged(nameof(IsInfoPanelOpen));
        OnPropertyChanged(nameof(IsDedupPanelOpen));
    }

    public void ToggleDedupPanel()
    {
        if (IsDedupPanelOpen) Settings.RightPanel.Show = false;
        else
        {
            if (SelectMode) SetSelectMode(false);
            Settings.RightPanel.Mode = "dedup";
            Settings.RightPanel.Show = true;
        }
        OnPropertyChanged(nameof(RightPanelContent));
        OnPropertyChanged(nameof(IsInfoPanelOpen));
        OnPropertyChanged(nameof(IsDedupPanelOpen));
    }

    // ---------------------------------------------------------------------------------
    // Metadata
    // ---------------------------------------------------------------------------------

    public async Task ToggleFavorite()
    {
        if (SelectMode)
        {
            var items = await SelectedItemsForAction();
            if (items is null || items.Count == 0) return;
            await SetFavorites(items, !items.All(i => i.File.IsFavorite == true));
            return;
        }
        if (SelectedFile is not { } item) return;
        bool value = item.File.IsFavorite != true;
        item.File.IsFavorite = value;
        MetaChanged(item);
        await Task.Run(() => AFile.UpdateColumn(item.Id, "is_favorite", value));
    }

    public async Task SetFavorites(List<FileItem> items, bool value)
    {
        if (!await ConfirmLargeBatch(items.Count)) return;
        var ids = items.Select(i => i.Id).ToList();
        try { await Task.Run(() => AFile.BatchUpdateMetadata(ids, value, null, null, null, null)); }
        catch (Exception e) { Log.Error(e.Message); return; }
        foreach (var item in items)
        {
            item.File.IsFavorite = value;
            MetaChanged(item);
        }
    }

    public async Task SetRating(int rating)
    {
        rating = Math.Clamp(rating, 0, 5);
        if (SelectMode)
        {
            if (SelectedCount == 0) return;
            var items = await SelectedItemsForAction();
            if (items is null || !await ConfirmLargeBatch(items.Count)) return;
            var ids = items.Select(i => i.Id).ToList();
            try { await Task.Run(() => AFile.BatchUpdateMetadata(ids, null, rating, null, null, null)); }
            catch (Exception e) { Log.Error(e.Message); return; }
            foreach (var item in items)
            {
                item.File.Rating = rating;
                MetaChanged(item);
            }
            return;
        }
        if (SelectedFile is not { } file) return;
        int normalized = file.File.Rating == rating ? 0 : rating;
        file.File.Rating = normalized;
        MetaChanged(file);
        await Task.Run(() => AFile.UpdateColumn(file.Id, "rating", normalized));
    }

    public async Task SetCulling(int flag)
    {
        flag = Math.Clamp(flag, 0, 2);
        List<FileItem> items;
        if (SelectMode)
        {
            if (SelectedCount == 0) return;
            items = await SelectedItemsForAction() ?? [];
            if (items.Count == 0 || !await ConfirmLargeBatch(items.Count)) return;
            var ids = items.Select(i => i.Id).ToList();
            try { await Task.Run(() => AFile.BatchUpdateMetadata(ids, null, null, flag, null, null)); }
            catch (Exception e) { Log.Error(e.Message); return; }
        }
        else
        {
            if (SelectedFile is not { } file) return;
            items = [file];
            try { await Task.Run(() => AFile.UpdateColumn(file.Id, "culling_flag", flag)); }
            catch (Exception e) { Log.Error(e.Message); return; }
        }
        foreach (var item in items)
        {
            item.File.CullingFlag = flag;
            MetaChanged(item);
        }
        AppEvents.Publish("culling-status-updated", (items.Select(i => i.Id).ToList(), flag));
    }

    public async Task Rotate(int delta)
    {
        if (SelectMode)
        {
            if (SelectedCount == 0) return;
            var items = await SelectedItemsForAction();
            if (items is null || !await ConfirmLargeBatch(items.Count)) return;
            var ids = items.Select(i => i.Id).ToList();
            try { await Task.Run(() => AFile.BatchUpdateMetadata(ids, null, null, null, delta, null)); }
            catch (Exception e) { Log.Error(e.Message); return; }
            foreach (var item in items)
            {
                item.Rotate += delta;
                item.File.Rotate = ((item.Rotate % 360) + 360) % 360;
                MetaChanged(item);
            }
            RowsUpdated?.Invoke();
            return;
        }
        if (SelectedFile is not { } file) return;
        file.Rotate += delta;
        int stored = ((file.Rotate % 360) + 360) % 360;
        file.File.Rotate = stored;
        MetaChanged(file);
        RowsUpdated?.Invoke();
        await Task.Run(() => AFile.UpdateColumn(file.Id, "rotate", stored));
    }

    public async Task EditComment()
    {
        var items = await ActionItems();
        if (items.Count == 0) return;
        var current = items.Count == 1 ? items[0].File.Comments ?? "" : "";
        var result = await Dialogs.Prompt(L.Get("msgbox.edit_comment.title"), current, L.Get("msgbox.edit_comment.placeholder"),
            L.Get("msgbox.ok"), multiLine: true);
        if (result is null) return;
        if (!await ConfirmLargeBatch(items.Count)) return;
        var ids = items.Select(i => i.Id).ToList();
        try
        {
            if (ids.Count == 1) await Task.Run(() => AFile.UpdateColumn(ids[0], "comments", result));
            else await Task.Run(() => AFile.BatchUpdateMetadata(ids, null, null, null, null, result));
        }
        catch (Exception e)
        {
            Log.Error(e.Message);
            return;
        }
        foreach (var item in items)
        {
            item.File.Comments = result;
            MetaChanged(item);
        }
    }

    public async Task EditTags()
    {
        var items = await ActionItems();
        if (items.Count == 0 || !await ConfirmLargeBatch(items.Count)) return;
        if (TagDialogRequested is { } handler) await handler(items.Select(i => i.Id).ToList());
    }

    public async Task AddToCollection()
    {
        var items = await ActionItems();
        if (items.Count == 0 || !await ConfirmLargeBatch(items.Count)) return;
        if (CollectionDialogRequested is { } handler) await handler(items.Select(i => i.Id).ToList());
    }

    /// <summary>Shares the chosen images to Community as new Works (see <see cref="CommunityActions"/>).</summary>
    public async Task ShareToCommunity() =>
        await CommunityFlow().ShareAsync((await ActionItems()).Where(i => i.IsImage).Select(i => (i.Id, i.Name)).ToList());

    /// <summary>Removes the chosen files from Community; the local files are never touched.</summary>
    public async Task RemoveFromCommunity() =>
        await CommunityFlow().RemoveAsync((await ActionItems()).Select(i => i.Id).ToList());

    /// <summary>Menu entry points: act on the file at <paramref name="index"/>, or the selection when it is -1 (as RunAction).</summary>
    public Task ShareToCommunityAt(int index) => AtIndex(index, ShareToCommunity);

    public Task RemoveFromCommunityAt(int index) => AtIndex(index, RemoveFromCommunity);

    Task AtIndex(int index, Func<Task> action)
    {
        if (IsSlideShow) return Task.CompletedTask;
        if (index >= 0) SelectedIndex = index;
        return action();
    }

    CommunityActions CommunityFlow() => new(new CommunityDialogs(ConfirmLargeBatch), CommunitySession.Instance, AppShareQueue.Instance);

    /// <summary>Update has_tags / has_collections flags after a dialog applied changes.</summary>
    public void ApplyFileFlags(IEnumerable<(FileId FileId, bool? HasTags, bool? HasCollections)> states)
    {
        var map = states.ToDictionary(s => s.FileId);
        foreach (var item in _files)
        {
            if (item is null || !map.TryGetValue(item.Id, out var s)) continue;
            if (s.HasTags is { } t) item.File.HasTags = t;
            if (s.HasCollections is { } c) item.File.HasCollections = c;
            MetaChanged(item);
        }
    }

    // ---------------------------------------------------------------------------------
    // Files
    // ---------------------------------------------------------------------------------

    public async Task Rename()
    {
        if (SelectMode || SelectedFile is not { } file || string.IsNullOrEmpty(file.FilePath)) return;
        var (name, ext) = Fmt.SplitFileName(file.Name);
        await Dialogs.MessageBox(new MessageBoxOptions
        {
            Title = L.Get("msgbox.rename_file.title"),
            ShowInput = true,
            InputText = name,
            InputPlaceholder = L.Get("msgbox.rename_file.placeholder"),
            InputExtension = ext,
            ValidateFileName = true,
            OkText = L.Get("msgbox.rename_file.ok"),
            OnOk = async result =>
            {
                var newName = ext.Length > 0 ? $"{result.Input}.{ext}" : result.Input;
                if (newName == file.Name) return null;
                var path = file.FilePath!;
                var newPath = await Task.Run(() => FileOperations.RenameFile(file.Id, path, newName));
                if (newPath is null) return L.Get("msgbox.rename_file.error");
                file.File.Name = newName;
                file.File.FilePath = newPath;
                MetaChanged(file);
                return null;
            },
        });
    }

    public async Task CopyToClipboard()
    {
        List<FileItem> items;
        long requested;
        if (SelectMode && SelectedCount > 0)
        {
            requested = SelectedCount;
            items = await SelectedItemsForAction() ?? [];
        }
        else if (SelectedFile is { } file)
        {
            items = [file];
            requested = 1;
        }
        else return;
        var paths = new List<string>();
        var seen = new HashSet<string>();
        foreach (var item in items)
        {
            if (string.IsNullOrEmpty(item.FilePath)) continue;
            var group = new List<string> { item.FilePath };
            if (item.File.MediaSubtype == "raw_jpeg_pair" && !string.IsNullOrEmpty(item.File.LivePhotoVideoPath)) group.Add(item.File.LivePhotoVideoPath);
            var unique = group.Where(p => !seen.Contains(p)).ToList();
            if (paths.Count + unique.Count > (SelectMode ? 20 : 10)) continue;
            foreach (var p in unique) { seen.Add(p); paths.Add(p); }
        }
        if (paths.Count == 0) return;
        IsProcessing = true;
        int copied;
        try { copied = await ImageUtil.CopyFilesToClipboard(paths); }
        catch { copied = 0; }
        finally { IsProcessing = false; }
        if (copied > 0)
        {
            Toast.Success(L.T("tooltip.copy_image.success", ("count", Fmt.Number(copied))));
            if (requested > 10) Toast.Warning(L.T("tooltip.copy_image.limit", ("count", 10)));
        }
        else Toast.Error(L.Get("tooltip.copy_image.failed"));
    }

    public async Task OpenInExternalApp(string? appId)
    {
        var items = SelectMode ? (SelectedCount > 0 ? await SelectedItemsForAction() ?? [] : []) : SelectedFile is { } f ? [f] : [];
        if (items.Count == 0) return;
        bool anyVideo = items.Any(i => i.IsVideo), anyImage = items.Any(i => i.IsImage);
        if (anyVideo && anyImage)
        {
            Toast.Warning(L.Get("tooltip.open_external.mixed_selection"));
            return;
        }
        var kind = anyVideo ? "video" : "image";
        var appPath = appId is null
            ? Settings.DefaultExternalApp(kind)?.Path
            : Settings.ExternalAppsFor(kind).FirstOrDefault(a => a.Id == appId)?.Path;
        if (string.IsNullOrEmpty(appPath))
        {
            Toast.Warning(L.Get("tooltip.open_external.no_app"));
            return;
        }
        var paths = items.Select(i => i.FilePath).Where(p => !string.IsNullOrEmpty(p)).Cast<string>().ToList();
        if (paths.Count == 0) return;
        if (paths.Count > ExternalOpenWarningThreshold)
        {
            bool ok = (await Dialogs.MessageBox(new MessageBoxOptions
            {
                Title = L.T("msgbox.open_external_many.title", ("count", paths.Count)),
                Message = L.T("msgbox.open_external_many.message", ("count", paths.Count)),
                OkText = L.Get("msgbox.open_external_many.ok"),
                WarningOk = true,
            })).IsOk;
            if (!ok) return;
        }
        try { Platform.OpenFilesWithApp(paths, appPath); }
        catch (Exception e)
        {
            Log.Error($"Failed to open external app: {e.Message}");
            Toast.Error(L.Get("tooltip.open_external.failed"));
        }
    }

    public async Task RefreshFile(FileItem file, bool showToast)
    {
        try
        {
            var path = file.FilePath ?? "";
            var updated = await Task.Run(() => AFile.UpdateFileInfo(file.Id, path, ScanStamp.Now()));
            if (updated is null)
            {
                if (showToast) Toast.Error(L.Get("tooltip.update_image.failed"));
                return;
            }
            file.Update(updated);
            file.Thumbnail = null;
            file.ThumbState = ThumbState.None;
            ThumbnailLoader.Instance.Request([file], force: true);
            FileContentChanged?.Invoke([file]);
            MetaChanged(file);
            if (showToast) Toast.Success(L.Get("tooltip.update_image.success"));
        }
        catch (Exception e)
        {
            Log.Error($"Failed to update file info: {e.Message}");
            if (showToast) Toast.Error(L.Get("tooltip.update_image.failed"));
        }
    }

    async Task SetAlbumCover()
    {
        if (SelectedFile is not { } file) return;
        if ((State.Album.Id ?? file.File.AlbumId) is not { } albumId) return;
        try
        {
            await Task.Run(() => Album.UpdateColumn(albumId, "cover_file_id", file.Id));
            AppEvents.Publish("album-cover-changed", new AlbumCoverChanged(albumId, file.Id));
            Toast.Success(L.Get("tooltip.set_album_cover.success"));
        }
        catch
        {
            Toast.Error(L.Get("tooltip.set_album_cover.failed"));
        }
    }

    async Task SetWallpaper()
    {
        if (SelectedFile is not { FilePath: { } path } file) return;
        var companion = file.File.MediaSubtype == "raw_jpeg_pair" ? file.File.LivePhotoVideoPath : null;
        try
        {
            await FileOperations.SetDesktopWallpaper(path, companion);
            Toast.Success(L.Get("tooltip.set_desktop_wallpaper.success"));
        }
        catch (Exception e)
        {
            Log.Error($"Failed to set desktop wallpaper: {e.Message}");
            Toast.Error(L.Get("tooltip.set_desktop_wallpaper.failed"));
        }
    }

    // ---------------------------------------------------------------------------------
    // Delete
    // ---------------------------------------------------------------------------------

    public async Task Trash()
    {
        if (SelectMode && SelectedCount == 0) return;
        var items = SelectMode ? await SelectedItemsForAction() : SelectedFile is { } f ? [f] : null;
        if (items is null || items.Count == 0) return;
        bool multi = SelectMode;
        int companions = Settings.Settings.GroupRawJpegPairs ? items.Count(i => i.File.MediaSubtype == "raw_jpeg_pair") : 0;

        string Message(bool permanently)
        {
            var baseText = permanently
                ? multi ? L.T("msgbox.permanent_delete.files_content", ("count", Fmt.Number(items.Count))) : L.T("msgbox.permanent_delete.file_content", ("file", items[0].Name))
                : multi ? L.T("msgbox.move_to_trash.files_content", ("count", Fmt.Number(items.Count))) : L.T("msgbox.move_to_trash.file_content", ("file", items[0].Name));
            if (companions > 0) baseText += "\n" + L.T("msgbox.move_to_trash.raw_jpeg_companions_content", ("count", Fmt.Number(companions)));
            return baseText;
        }

        var result = await Dialogs.MessageBox(new MessageBoxOptions
        {
            Title = L.Get("msgbox.move_to_trash.title"),
            Message = Message(false),
            OkText = L.Get("msgbox.move_to_trash.ok"),
            WarningOk = true,
            CheckboxText = L.Get("msgbox.permanent_delete.checkbox"),
        });
        if (!result.IsOk) return;
        await DeleteItems(items, result.Checked);
    }

    /// <summary>Delete (or trash) files; returns the ids that were removed.</summary>
    public async Task<HashSet<FileId>> DeleteItems(List<FileItem> items, bool permanently)
    {
        var request = items.Where(i => !string.IsNullOrEmpty(i.FilePath))
            .Select(i => new BatchDeleteFile { FileId = i.Id, FilePath = i.FilePath! }).ToList();
        BatchDeleteResult result;
        IsProcessing = true;
        try { result = await Task.Run(() => FileOperations.DeleteFilesGrouped(request, permanently)); }
        catch (Exception e)
        {
            Log.Error($"Delete failed: {e.Message}");
            Toast.Error(items.Count > 1 || SelectMode ? L.Get(permanently ? "msgbox.permanent_delete.files_error" : "msgbox.move_to_trash.files_error")
                : L.Get(permanently ? "msgbox.permanent_delete.file_error" : "msgbox.move_to_trash.file_error"));
            return [];
        }
        finally { IsProcessing = false; }

        var deleted = result.DeletedFileIds.ToHashSet();
        var affectedAlbums = items.Where(i => deleted.Contains(i.Id)).Select(i => i.File.AlbumId).OfType<AlbumId>().Distinct().ToList();
        if (deleted.Count > 0)
        {
            RemoveFromList(deleted);
            AppEvents.Publish("files-deleted-content", deleted.ToList());
            if (items.Count == 1 && !SelectMode)
                Toast.Success(L.T(permanently ? "msgbox.permanent_delete.file_success" : "msgbox.move_to_trash.file_success", ("file", items[0].Name)));
            else
                Toast.Success(L.T(permanently ? "msgbox.permanent_delete.files_success" : "msgbox.move_to_trash.files_success", ("count", Fmt.Number(deleted.Count))));
            await RefreshAffectedAlbums(affectedAlbums);
        }
        if (result.FailedCount > 0)
        {
            var trashFailed = items.Where(i => result.TrashFailedFileIds.Contains(i.Id)).ToList();
            if (!permanently && trashFailed.Count > 0)
            {
                bool retry = (await Dialogs.MessageBox(new MessageBoxOptions
                {
                    Title = L.Get("msgbox.trash_failed.title"),
                    Message = trashFailed.Count == 1
                        ? L.T("msgbox.trash_failed.file_content", ("file", trashFailed[0].Name))
                        : L.T("msgbox.trash_failed.files_content", ("count", Fmt.Number(trashFailed.Count))),
                    OkText = L.Get("msgbox.trash_failed.ok"),
                    WarningOk = true,
                })).IsOk;
                if (retry) deleted.UnionWith(await DeleteItems(trashFailed, true));
            }
            else
            {
                Toast.Error(items.Count > 1 ? L.Get(permanently ? "msgbox.permanent_delete.files_error" : "msgbox.move_to_trash.files_error")
                    : L.Get(permanently ? "msgbox.permanent_delete.file_error" : "msgbox.move_to_trash.file_error"));
            }
        }
        return deleted;
    }

    async Task RemoveFromCurrentCollection()
    {
        if (_query.Source != QuerySource.Collection || _query.CollectionId is not { } collectionId) return;
        var items = await ActionItems();
        if (items.Count == 0) return;
        var ids = items.Select(i => i.Id).ToList();
        try { await Task.Run(() => ACollection.RemoveFiles(collectionId, ids)); }
        catch (Exception e)
        {
            Log.Error(e.Message);
            // The Community Collection refuses: its files leave only by removing them from Community.
            if (e is PhotoLibraryException) Toast.Error(e.Message);
            return;
        }
        RemoveFromList(ids.ToHashSet());
        Toast.Success(L.T("collection.removed_toast", ("count", ids.Count)));
        AppEvents.Publish("collections-changed");
    }

    public async Task RemoveSelectedFromCollection() => await RemoveFromCurrentCollection();

    static async Task RefreshAffectedAlbums(IEnumerable<AlbumId> albumIds)
    {
        var ids = albumIds.Distinct().ToList();
        if (ids.Count == 0) return;
        var albums = await Task.Run(() => ids.Select(id => { try { return Album.RecountAlbum(id); } catch { return null; } }).Where(a => a is not null).ToList());
        if (albums.Count > 0) AppEvents.Publish("albums-refreshed", new AlbumsRefreshed(albums!, false));
        AppEvents.Publish("library-counts-changed");
    }

    // ---------------------------------------------------------------------------------
    // Move / copy
    // ---------------------------------------------------------------------------------

    enum ConflictChoice { Skip, KeepBoth, Replace }

    static async Task<(ConflictChoice Choice, bool ApplyAll)> AskConflict(string name, string destination, bool showApplyAll, bool allowReplace)
    {
        var dialog = new FileConflictDialog(name, destination, showApplyAll, allowReplace);
        var result = await Dialogs.Show(dialog) as FileConflictResult;
        return result is null ? (ConflictChoice.Skip, false) : (result.Policy switch
        {
            "replace" => ConflictChoice.Replace,
            "keep_both" => ConflictChoice.KeepBoth,
            _ => ConflictChoice.Skip,
        }, result.ApplyAll);
    }

    static string PolicyName(ConflictChoice c) => c == ConflictChoice.Replace ? "replace" : "keep_both";

    static async Task<(ConflictChoice Choice, bool ApplyAll)> ResolveConflict(string sourcePath, string name, string destPath,
        ConflictChoice? applyAll, bool showApplyAll, bool sameDestinationMeansSkip)
    {
        var destination = Path.Combine(destPath, name);
        bool same = Fmt.NormalizePathForCompare(sourcePath) == Fmt.NormalizePathForCompare(destination);
        if (same && sameDestinationMeansSkip)
        {
            Toast.Info(L.Get("msgbox.file_conflict.same_folder"));
            return (ConflictChoice.Skip, false);
        }
        if (!Utils.PathExists(destination)) return (ConflictChoice.KeepBoth, false);
        if (applyAll is { } all && !(same && all == ConflictChoice.Replace)) return (all, true);
        return await AskConflict(name, destPath, showApplyAll, !same);
    }

    static async Task<(AlbumId AlbumId, FolderId FolderId)?> ResolveLibraryDestination(string destPath)
    {
        return await Task.Run<(AlbumId, FolderId)?>(() =>
        {
            try
            {
                var album = Album.GetAllAlbums().FirstOrDefault(a => Fmt.IsWithinRootPath(destPath, a.Path));
                if (album?.Id is not { } albumId) return null;
                var folder = FileOperations.SelectFolder(albumId, destPath);
                return folder.Id is { } folderId ? (albumId, folderId) : null;
            }
            catch { return null; }
        });
    }

    string SourceLabel(List<FileItem> files) =>
        SelectMode ? L.T("toolbar.filter.select_count", ("count", Fmt.Number(files.Count))) : files.FirstOrDefault()?.Name ?? "";

    /// <summary>Move within the library (MoveTo dialog: pick an album folder).</summary>
    public async Task MoveWithinLibrary()
    {
        var items = await ActionItems();
        if (items.Count == 0 || MoveToDialogRequested is null) return;
        var title = L.T("msgbox.move_to.title", ("source", SelectMode
            ? L.T("toolbar.filter.select_count", ("count", Fmt.Number(SelectedCount)))
            : Fmt.ShortenFilename(items[0].Name, 32)));
        var dest = await MoveToDialogRequested(title);
        if (dest is not { } d) return;
        if (!await ConfirmLargeBatch(items.Count)) return;
        var folderId = d.FolderId;
        if (folderId is null)
        {
            try { folderId = (await Task.Run(() => FileOperations.SelectFolder(d.AlbumId, d.FolderPath))).Id; }
            catch { }
        }
        if (folderId is not { } destFolderId)
        {
            Toast.Error(L.T("msgbox.move_to.error", ("source", SourceLabel(items)), ("dest", Fmt.FolderName(d.FolderPath))));
            return;
        }
        var destLabel = Fmt.FolderName(d.FolderPath);
        var sourceLabel = SourceLabel(items);
        var moved = new List<FileItem>();
        IsProcessing = true;
        try
        {
            await Parallel.ForEachAsync(items, new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (item, _) =>
            {
                if (string.IsNullOrEmpty(item.FilePath)) return;
                try
                {
                    await Task.Run(() => FileOperations.MoveFile(item.Id, item.FilePath, destFolderId, d.FolderPath, "keep_both"));
                    lock (moved) moved.Add(item);
                }
                catch (Exception e) { Log.Error($"Move failed for {item.FilePath}: {e.Message}"); }
            });
        }
        finally { IsProcessing = false; }
        if (moved.Count > 0)
        {
            RemoveFromList(moved.Select(m => m.Id).ToHashSet());
            Toast.Success(L.T("msgbox.move_to.success", ("source", sourceLabel), ("dest", destLabel)));
        }
        if (moved.Count < items.Count) Toast.Error(L.T("msgbox.move_to.error", ("source", sourceLabel), ("dest", destLabel)));
        await RefreshAffectedAlbums(moved.Select(m => m.File.AlbumId).OfType<AlbumId>().Append(d.AlbumId));
        if (moved.Count > 0 && (IsGrouped || EffectiveGroupBy > 0)) ScheduleUpdate(true, preserveIndex: true);
    }

    public async Task MoveToFolder()
    {
        var files = await ActionItems();
        if (files.Count == 0) return;
        var destPath = await Dialogs.PickFolder(L.Get("msgbox.move_to_folder.title"));
        if (destPath is null || !await ConfirmLargeBatch(files.Count)) return;
        var sourceLabel = SourceLabel(files);
        var library = await ResolveLibraryDestination(destPath);
        if (library is null)
        {
            bool ok = (await Dialogs.MessageBox(new MessageBoxOptions
            {
                Title = L.Get("msgbox.move_to_folder.confirm_title"),
                Message = L.T("msgbox.move_to_folder.warning", ("source", sourceLabel), ("dest", destPath)),
                OkText = L.Get("msgbox.move_to_folder.ok"),
                WarningOk = true,
            })).IsOk;
            if (!ok) return;
        }
        ConflictChoice? applyAll = null;
        var operations = new List<(FileItem File, ConflictChoice Choice)>();
        foreach (var file in files)
        {
            if (string.IsNullOrEmpty(file.FilePath)) continue;
            var (choice, all) = await ResolveConflict(file.FilePath, file.Name, destPath, applyAll, files.Count > 1, true);
            if (all) applyAll = choice;
            if (choice != ConflictChoice.Skip) operations.Add((file, choice));
        }
        var moved = new List<FileItem>();
        bool failed = false;
        IsProcessing = true;
        try
        {
            foreach (var (file, choice) in operations)
            {
                try
                {
                    var path = file.FilePath!;
                    if (library is { } lib) await Task.Run(() => FileOperations.MoveFile(file.Id, path, lib.FolderId, destPath, PolicyName(choice)));
                    else await Task.Run(() => FileOperations.MoveFileOutsideLibrary(file.Id, path, destPath, PolicyName(choice)));
                    moved.Add(file);
                }
                catch (Exception e)
                {
                    failed = true;
                    Log.Error($"Move failed: {e.Message}");
                }
            }
        }
        finally { IsProcessing = false; }
        var destLabel = Fmt.FolderName(destPath);
        if (moved.Count > 0)
        {
            RemoveFromList(moved.Select(m => m.Id).ToHashSet());
            Toast.Success(L.T("msgbox.move_to_folder.success", ("source", sourceLabel), ("dest", destLabel)));
            await RefreshAffectedAlbums(moved.Select(m => m.File.AlbumId).Append(library?.AlbumId).OfType<AlbumId>());
            if (IsGrouped || EffectiveGroupBy > 0) ScheduleUpdate(true, preserveIndex: true);
        }
        if (failed) Toast.Error(L.T("msgbox.move_to_folder.error", ("source", sourceLabel), ("dest", destLabel)));
    }

    public async Task CopyToFolder()
    {
        var destPath = await Dialogs.PickFolder(L.Get("msgbox.copy_to_folder.title"));
        if (destPath is null) return;
        var files = await ActionItems();
        if (files.Count == 0 || !await ConfirmLargeBatch(files.Count)) return;
        var library = await ResolveLibraryDestination(destPath);
        var destLabel = Fmt.FolderName(destPath);
        var sourceLabel = SourceLabel(files);
        ConflictChoice? applyAll = null;
        var operations = new List<(FileItem File, ConflictChoice Choice)>();
        foreach (var file in files)
        {
            if (string.IsNullOrEmpty(file.FilePath)) continue;
            var (choice, all) = await ResolveConflict(file.FilePath, file.Name, destPath, applyAll, files.Count > 1, false);
            if (all) applyAll = choice;
            if (choice != ConflictChoice.Skip) operations.Add((file, choice));
        }
        int success = 0, copyFailed = 0, indexFailed = 0;
        IsProcessing = true;
        try
        {
            foreach (var (file, choice) in operations)
            {
                string copied;
                try { copied = await Task.Run(() => FileOperations.CopyFile(file.FilePath!, destPath, PolicyName(choice))); }
                catch (Exception e)
                {
                    copyFailed++;
                    Log.Error($"Copy failed: {e.Message}");
                    continue;
                }
                if (library is { } lib)
                {
                    try { await Task.Run(() => FileOperations.AddFileToDb(lib.FolderId, copied)); }
                    catch
                    {
                        indexFailed++;
                        continue;
                    }
                }
                success++;
            }
        }
        finally { IsProcessing = false; }
        if (success > 0)
        {
            Toast.Success(L.T("msgbox.copy_to_folder.success", ("source", sourceLabel), ("dest", destLabel)));
            if (library is { } lib)
            {
                await RefreshAffectedAlbums([lib.AlbumId]);
                ScheduleUpdate(true, preserveIndex: true);
            }
        }
        if (copyFailed > 0) Toast.Error(L.T("msgbox.copy_to_folder.error", ("source", sourceLabel), ("dest", destLabel)));
        if (indexFailed > 0) Toast.Error(L.T("msgbox.copy_to_folder.index_error", ("count", Fmt.Number(indexFailed))));
    }

    // ---------------------------------------------------------------------------------
    // Import (drop / paste)
    // ---------------------------------------------------------------------------------

    /// <summary>Destination folder for imports: the selected album folder (or album root).</summary>
    public async Task<(AlbumId AlbumId, FolderId FolderId, string FolderPath)?> CurrentImportDestination()
    {
        if (Settings.Main.SidebarIndex != Sidebar.Album || Session.ActivePane == "collection" || State.Album.Id is not { } albumId) return null;
        var folderPath = State.Album.FolderPath;
        if (State.Album.Selected || string.IsNullOrEmpty(folderPath))
        {
            var album = await Task.Run(() => { try { return Album.GetAlbumById(albumId); } catch { return null; } });
            if (album is null) return null;
            folderPath = album.Path;
        }
        try
        {
            var folder = await Task.Run(() => FileOperations.SelectFolder(albumId, folderPath));
            return folder.Id is { } id ? (albumId, id, folderPath) : null;
        }
        catch { return null; }
    }

    public bool AcceptsDrops => Settings.Main.SidebarIndex == Sidebar.Album && Session.ActivePane != "collection" && State.Album.Id is not null && TempViewMode == "none";

    public async Task ImportPaths(IReadOnlyList<string> paths)
    {
        if (!AcceptsDrops)
        {
            await Dialogs.Alert(L.Get("msgbox.drop_import.title"), L.Get("msgbox.drop_import.message"));
            return;
        }
        var dest = await CurrentImportDestination();
        if (dest is not { } d) return;
        int imported = 0;
        foreach (var path in paths.Distinct())
        {
            try
            {
                await Task.Run(() => FileOperations.ImportFile(path, d.FolderId, d.FolderPath));
                imported++;
            }
            catch (Exception e) { Log.Error($"Import failed for {path}: {e.Message}"); }
        }
        if (imported > 0)
        {
            await RefreshAffectedAlbums([d.AlbumId]);
            ScheduleUpdate(true, preserveIndex: true);
            Toast.Success(L.T("msgbox.drop_import.success", ("count", imported)));
        }
        else Toast.Warning(L.Get("msgbox.drop_import.no_files"));
    }

    public async Task PasteClipboard()
    {
        var dest = await CurrentImportDestination();
        if (dest is not { } d) return;
        try
        {
            var files = await Task.Run(() => FileOperations.ImportClipboard(d.FolderId, d.FolderPath));
            if (files.Count == 0) return;
            await RefreshAffectedAlbums([d.AlbumId]);
            ScheduleUpdate(true, preserveIndex: true);
            Toast.Success(L.T("msgbox.drop_import.success", ("count", files.Count)));
        }
        catch (Exception e)
        {
            Log.Error($"Paste failed: {e.Message}");
            Toast.Warning(L.Get("msgbox.drop_import.no_files"));
        }
    }

    /// <summary>After the image editor saved: reload the edited file or index the new copy.</summary>
    public async Task OnFileSaved(bool success, bool saveAsNew, string? filePath, FolderId? folderId)
    {
        if (!success)
        {
            Toast.Error(L.Get("tooltip.save_image.failed"));
            return;
        }
        if (saveAsNew && filePath is not null)
        {
            if ((folderId ?? SelectedFile?.File.FolderId) is { } targetFolder)
            {
                try { await Task.Run(() => FileOperations.AddFileToDb(targetFolder, filePath)); } catch { }
            }
            ScheduleUpdate(true, preserveIndex: true);
            Toast.Success(L.Has("tooltip.save_image.save_as_success") ? L.Get("tooltip.save_image.save_as_success") : L.Get("tooltip.save_image.success"));
            return;
        }
        if (SelectedFile is { } saved)
        {
            if (saved.Rotate % 360 != 0)
            {
                saved.Rotate = 0;
                saved.File.Rotate = 0;
                await Task.Run(() => AFile.UpdateColumn(saved.Id, "rotate", 0));
            }
            await RefreshFile(saved, false);
        }
        Toast.Success(L.Get("tooltip.save_image.success"));
    }
}

/// <summary>Payload of "albums-refreshed": updated album records; refreshFolders=false skips folder trees.</summary>
public sealed record AlbumsRefreshed(IReadOnlyList<Album> Albums, bool RefreshFolders);
