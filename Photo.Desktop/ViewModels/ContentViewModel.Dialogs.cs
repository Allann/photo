using Photo.Desktop.Infrastructure;
using Photo.Desktop.Models;
using Photo.Desktop.Services;
using Photo.Desktop.Views.Dialogs;

namespace Photo.Desktop.ViewModels;

/// <summary>Applying the results of the tag / collection dialogs to the loaded list (Content.vue syncTagStates / handleCollectionsAdded).</summary>
public sealed partial class ContentViewModel
{
    public void OnTagStates(IEnumerable<ATagFileState> states) =>
        ApplyFileFlags(states.Select(s => (s.FileId, (bool?)s.HasTags, (bool?)null)));

    public async Task OnCollectionsApplied(CollectionsApplied result)
    {
        if (result.AddedFileIds.Count > 0) Toast.Success(L.T("collection.added_toast", ("count", result.AddedFileIds.Count)));
        if (result.SkippedFileIds.Count > 0) Toast.Info(L.T("collection.already_exists_toast", ("count", result.SkippedFileIds.Count)));
        var flags = result.AddedFileIds.Select(id => (id, (bool?)null, (bool?)true)).ToList();
        if (result.RemovedCollectionIds.Count > 0)
        {
            var removedFrom = result.FileIds.Where(id => !result.AddedFileIds.Contains(id)).ToList();
            var states = await Task.Run(() => removedFrom.Select(id =>
            {
                try { return (id, (bool?)null, (bool?)(ACollection.ForFile(id).Count > 0)); }
                catch { return (id, (bool?)null, (bool?)null); }
            }).ToList());
            flags.AddRange(states);
        }
        ApplyFileFlags(flags);
        if (result.AddedFileIds.Count > 0) AppEvents.Publish("collection-files-dropped", result.AddedFileIds.ToList());
        if (_query.Source == QuerySource.Collection && _query.CollectionId is { } current && result.RemovedCollectionIds.Contains(current))
        {
            if (IsGrouped) ScheduleUpdate(true, preserveIndex: true);
            else RemoveFilesFromList(result.FileIds.ToHashSet());
            AppEvents.Publish("collections-changed");
        }
        if (result.Failed > 0) Toast.Error(L.T("collection.add_failed_toast", ("count", result.Failed)));
    }

    public void OnCollectionDeleted(CollectionId collectionId)
    {
        if (_query.Source == QuerySource.Collection && _query.CollectionId == collectionId)
        {
            Session.ActivePane = "main";
            State.Collection.SelectedId = null;
            Settings.Main.SidebarIndex = Sidebar.Library;
            State.Library.Item = LibItem.All;
        }
        ScheduleUpdate(true, preserveIndex: true);
    }

    /// <summary>Index of a file in the list, loading its page if needed (resolveFileIndexForDedup); -1 when absent.</summary>
    public async Task<int> ResolveFileIndex(FileId fileId)
    {
        for (int i = 0; i < _files.Length; i++)
            if (_files[i]?.Id == fileId) return i;
        if (IsGrouped) return -1;
        var query = _query;
        long position = await Task.Run(() => { try { return query.FilePosition(fileId); } catch { return -1L; } });
        if (position < 0 || position >= _files.Length) return -1;
        var item = await EnsureFile((int)position);
        return item?.Id == fileId ? (int)position : -1;
    }

    // ---------------------------------------------------------------------------------
    // Dedup pane deletion (openTrashMsgbox with a dedup group / openAllDuplicatesTrashMsgbox)
    // ---------------------------------------------------------------------------------

    /// <summary>Scope of the duplicate / similar scans: the current query, collection or explicit file ids.</summary>
    public (QueryParams? Params, CollectionId? CollectionId, List<FileId>? FileIds, string Key) DedupScope()
    {
        var q = _query;
        List<FileId>? ids = q.Source switch
        {
            QuerySource.Search => q.SearchFiles.Select(f => f.Id).OfType<FileId>().ToList(),
            QuerySource.Smart => null,
            _ => null,
        };
        var collection = q.Source == QuerySource.Collection ? q.CollectionId : null;
        var p = q.Params;
        string key = $"query:{System.Text.Json.JsonSerializer.Serialize(p)}|collection:{collection}|files:{(ids is null ? "null" : string.Join(',', ids))}|smart:{(q.Source == QuerySource.Smart ? System.Text.Json.JsonSerializer.Serialize(q.Smart) : "")}";
        return (q.Source == QuerySource.Smart ? null : p, collection, ids, key);
    }

    /// <summary>Confirm and delete files chosen in the dedup pane; returns the deleted ids.</summary>
    public async Task<HashSet<FileId>> DeleteDedupFiles(IReadOnlyList<AFile> files, long reclaimBytes, bool similar)
    {
        if (files.Count == 0) return [];
        var result = await Dialogs.MessageBox(new MessageBoxOptions
        {
            Title = L.Get("msgbox.move_to_trash.title"),
            Message = L.T("msgbox.move_to_trash.files_content", ("count", Fmt.Number(files.Count)))
                      + (reclaimBytes > 0 ? $"\n{L.Get("info_panel.dedup.reclaimable_size")}: {Fmt.FileSize(reclaimBytes)}" : ""),
            OkText = L.Get("msgbox.move_to_trash.ok"),
            WarningOk = true,
            CheckboxText = L.Get("msgbox.permanent_delete.checkbox"),
        });
        if (!result.IsOk) return [];
        bool permanently = result.Checked;
        if (!permanently && !similar)
        {
            // Exact duplicates go through the dedup service so its tables stay consistent.
            var ids = files.Select(f => f.Id).OfType<FileId>().ToList();
            DedupDeleteResult r;
            IsProcessing = true;
            try { r = await Task.Run(() => Dedup.Delete(new DedupDeleteRequest { FileIds = ids })); }
            catch (Exception e)
            {
                Toast.Error(e.Message);
                return [];
            }
            finally { IsProcessing = false; }
            var deleted = r.DeletedFileIds.ToHashSet();
            AfterExternalDelete(deleted, files, permanently);
            if (r.TrashFailedFileIds.Count > 0)
            {
                var failed = files.Where(f => f.Id is { } id && r.TrashFailedFileIds.Contains(id)).Select(f => new FileItem(f)).ToList();
                bool retry = (await Dialogs.MessageBox(new MessageBoxOptions
                {
                    Title = L.Get("msgbox.trash_failed.title"),
                    Message = L.T("msgbox.trash_failed.files_content", ("count", Fmt.Number(failed.Count))),
                    OkText = L.Get("msgbox.trash_failed.ok"),
                    WarningOk = true,
                })).IsOk;
                if (retry) deleted.UnionWith(await DeleteItems(failed, true));
            }
            else if (r.FailedCount > 0) Toast.Error(L.Get("msgbox.move_to_trash.files_error"));
            return deleted;
        }
        return await DeleteItems(files.Select(f => new FileItem(f)).ToList(), permanently);
    }

    /// <summary>Delete every removable duplicate copy (the "delete all" bulk action).</summary>
    public async Task<bool> DeleteAllDuplicates(long fileCount, long reclaimBytes)
    {
        if (fileCount <= 0) return false;
        bool ok = await Dialogs.Confirm(L.Get("msgbox.move_to_trash.title"),
            L.T("msgbox.move_to_trash.removable_files_content", ("count", Fmt.Number(fileCount)))
            + (reclaimBytes > 0 ? $"\n{L.Get("info_panel.dedup.reclaimable_size")}: {Fmt.FileSize(reclaimBytes)}" : ""),
            L.Get("msgbox.move_to_trash.ok"), warning: true);
        if (!ok) return false;
        DedupDeleteResult r;
        IsProcessing = true;
        try { r = await Task.Run(() => Dedup.Delete(new DedupDeleteRequest { DeleteAll = true })); }
        catch (Exception e)
        {
            Toast.Error(e.Message);
            return false;
        }
        finally { IsProcessing = false; }
        AfterExternalDelete(r.DeletedFileIds.ToHashSet(), [], false);
        if (r.FailedCount > 0) Toast.Error(L.Get("msgbox.move_to_trash.files_error"));
        return true;
    }

    void AfterExternalDelete(HashSet<FileId> deleted, IReadOnlyList<AFile> files, bool permanently)
    {
        if (deleted.Count == 0) return;
        RemoveFromList(deleted);
        AppEvents.Publish("files-deleted-content", deleted.ToList());
        Toast.Success(L.T(permanently ? "msgbox.permanent_delete.files_success" : "msgbox.move_to_trash.files_success", ("count", Fmt.Number(deleted.Count))));
        _ = RefreshAffectedAlbums(files.Where(f => f.Id is { } id && deleted.Contains(id)).Select(f => f.AlbumId).OfType<AlbumId>().Distinct());
        AppEvents.Publish("library-counts-changed");
    }

    /// <summary>Dedup keep / duplicate markers on thumbnails (dedup-status-updated).</summary>
    public Dictionary<FileId, string> DedupStatuses { get; private set; } = new();

    public event Action? DedupStatusesChanged;

    public void SetDedupStatuses(Dictionary<FileId, string> statuses)
    {
        DedupStatuses = statuses;
        DedupStatusesChanged?.Invoke();
    }

    /// <summary>Gallery items dropped on an album folder: move them there, or copy with the copy modifier (clearContentInternalDrag).</summary>
    public async Task DropOnFolder(IReadOnlyList<FileId> fileIds, AlbumId albumId, string destPath, bool copy)
    {
        if (fileIds.Count == 0 || string.IsNullOrEmpty(destPath)) return;
        if (!await ConfirmLargeBatch(fileIds.Count)) return;
        var loaded = _files.Where(f => f is not null && fileIds.Contains(f.Id)).ToDictionary(f => f!.Id, f => f!.File);
        var missing = fileIds.Where(id => !loaded.ContainsKey(id)).ToList();
        if (missing.Count > 0)
            foreach (var f in await Task.Run(() => { try { return AFile.GetFilesByIds(missing); } catch { return []; } }))
                if (f.Id is { } id) loaded[id] = f;
        AFolder? folder = await Task.Run(() => { try { return FileOperations.SelectFolder(albumId, destPath); } catch { return null; } });
        if (folder?.Id is not { } folderId) return;
        int done = 0, indexFailures = 0;
        var affected = new HashSet<AlbumId> { albumId };
        var moved = new HashSet<FileId>();
        IsProcessing = true;
        try
        {
            foreach (var file in loaded.Values)
            {
                if (string.IsNullOrEmpty(file.FilePath)) continue;
                if (!copy && file.FolderId == folderId) continue;
                try
                {
                    if (copy)
                    {
                        var copied = await Task.Run(() => FileOperations.CopyFile(file.FilePath, destPath, "keep_both"));
                        try
                        {
                            await Task.Run(() => FileOperations.AddFileToDb(folderId, copied));
                            done++;
                        }
                        catch { indexFailures++; }
                    }
                    else
                    {
                        if (file.Id is not { } fileId) continue;
                        await Task.Run(() => FileOperations.MoveFile(fileId, file.FilePath, folderId, destPath, "keep_both"));
                        done++;
                        moved.Add(fileId);
                        if (file.AlbumId is { } sourceAlbum) affected.Add(sourceAlbum);
                    }
                }
                catch (Exception e) { Log.Error($"Drop {(copy ? "copy" : "move")} failed for {file.FilePath}: {e.Message}"); }
            }
        }
        finally { IsProcessing = false; }
        if (done > 0)
        {
            await RefreshAffectedAlbums(affected);
            AppEvents.Publish("library-counts-changed");
            ScheduleUpdate(true, preserveIndex: true);
        }
        if (indexFailures > 0) Toast.Error(L.T("msgbox.copy_to_folder.index_error", ("count", Fmt.Number(indexFailures))));
    }
}
