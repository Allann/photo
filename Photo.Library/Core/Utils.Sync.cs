using System.Collections.Concurrent;
using Photo.Library.Data;
using Photo.Library.Host;
using Photo.Library.Services;

namespace Photo.Library.Core;

public sealed class FolderMtimeSyncResult
{
    public long DirtyFolderCount { get; set; }
    public long NewFolderCount { get; set; }
    public long NewFileCount { get; set; }
    public long UpdatedFileCount { get; set; }
    public long DeletedFileCount { get; set; }
    public long RenameCount { get; set; }
    public long DeletedFolderCount { get; set; }
    public List<FolderPathMigration> FolderPathMigrations { get; set; } = [];
}

[CamelCase]
public sealed class FolderPathMigration
{
    public AlbumId AlbumId { get; set; }
    public string OldPath { get; set; } = "";
    public string NewPath { get; set; } = "";
}

public sealed class IndexProgressPayload
{
    public AlbumId AlbumId { get; set; }
    public string Phase { get; set; } = "";
    public long Current { get; set; }
    public long Discovered { get; set; }
    public long Processed { get; set; }
    public long SearchReady { get; set; }
    public long Total { get; set; }
    public long SearchTotal { get; set; }
    public long CurrentSize { get; set; }
    public long Skipped { get; set; }
    public long SkippedSize { get; set; }
    public long Failed { get; set; }
    public long FailedSize { get; set; }
    public long ScanTotal { get; set; }
    public long ScanTotalSize { get; set; }
}

public sealed class IndexFinishedPayload
{
    public AlbumId AlbumId { get; set; }
    public string Phase { get; set; } = "";
    public long Indexed { get; set; }
    public long Processed { get; set; }
    public long SearchReady { get; set; }
    public long Total { get; set; }
    public long SearchTotal { get; set; }
    public long Skipped { get; set; }
    public long SkippedSize { get; set; }
    public long Failed { get; set; }
    public long FailedSize { get; set; }
    public long ScanTotal { get; set; }
    public long ScanTotalSize { get; set; }
}

public static partial class Utils
{
    sealed record SyncedFileTask(FileId FileId, string FilePath, long FileType, int Orientation, AlbumId AlbumId, bool InvalidateThumbnail);

    sealed class FolderSyncOutcome
    {
        public long NewFileCount, UpdatedFileCount, DeletedFileCount, RenameCount;
        public List<SyncedFileTask> Tasks = [];
    }

    const int FolderSyncThumbnailSize = 512;

    // Only one background folder sync runs at a time; a new sync invalidates the previous generation.
    static long _folderSyncGeneration;
    static readonly HashSet<AlbumId> ActiveAlbumScans = [];
    static readonly ConcurrentDictionary<AlbumId, object> AlbumSyncLocks = new();
    static readonly Dictionary<AlbumId, int> RemovingAlbums = [];

    sealed class AlbumScanGuard : IDisposable
    {
        readonly AlbumId _albumId;
        public AlbumScanGuard(AlbumId albumId)
        {
            if (AlbumRemovalPending(albumId)) throw new PhotoLibraryException($"Album {albumId} is being removed");
            lock (ActiveAlbumScans)
            {
                if (!ActiveAlbumScans.Add(albumId)) throw new PhotoLibraryException($"Album {albumId} is already being scanned");
            }
            _albumId = albumId;
        }
        public void Dispose() { lock (ActiveAlbumScans) ActiveAlbumScans.Remove(_albumId); }
    }

    /// <summary>Marks an album as being removed so no new scan can start while it is deleted.</summary>
    public sealed class AlbumRemovalGuard : IDisposable
    {
        readonly AlbumId _albumId;
        public AlbumRemovalGuard(AlbumId albumId)
        {
            _albumId = albumId;
            lock (RemovingAlbums) RemovingAlbums[albumId] = RemovingAlbums.GetValueOrDefault(albumId) + 1;
        }
        public void Dispose()
        {
            lock (RemovingAlbums)
            {
                if (RemovingAlbums.GetValueOrDefault(_albumId) <= 1) RemovingAlbums.Remove(_albumId);
                else RemovingAlbums[_albumId]--;
            }
        }
    }

    static bool AlbumRemovalPending(AlbumId albumId) { lock (RemovingAlbums) return RemovingAlbums.ContainsKey(albumId); }

    static bool AlbumScanActive(AlbumId albumId) { lock (ActiveAlbumScans) return ActiveAlbumScans.Contains(albumId); }

    public static object AlbumSyncLock(AlbumId albumId) => AlbumSyncLocks.GetOrAdd(albumId, _ => new object());

    /// <summary>Drop the per-album sync lock entry after deletion.</summary>
    public static void ReleaseAlbumSyncLock(AlbumId albumId) => AlbumSyncLocks.TryRemove(albumId, out _);

    public static async Task WaitForAlbumScanEnd(AlbumId albumId)
    {
        // Bounded wait: the scan honors the cancellation flag, so it should finish shortly.
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (AlbumScanActive(albumId))
        {
            if (DateTime.UtcNow >= deadline) throw new PhotoLibraryException($"Timed out waiting for album {albumId} scan to finish");
            await Task.Delay(10);
        }
    }

    static bool SyncGenerationValid(long generation) => Interlocked.Read(ref _folderSyncGeneration) == generation;

    static bool IsPathNotFound(string err) =>
        err.Contains("No such file or directory") || err.Contains("The system cannot find the file specified");

    public static void StartFolderMtimeSync()
    {
        long generation = Interlocked.Increment(ref _folderSyncGeneration);
        _ = Task.Run(() =>
        {
            try
            {
                var (result, tasks) = SyncDirtyFoldersByMtime(generation);
                if (!SyncGenerationValid(generation)) return;
                if (result.FolderPathMigrations.Count > 0)
                    Events.Emit("album-folder-paths-migrated", result.FolderPathMigrations);
                foreach (var task in tasks) ScheduleSyncedFileProcessing(task);
                if (result.DirtyFolderCount > 0 || result.NewFolderCount > 0)
                {
                    Events.Emit("library-folder-sync-finished", result);
                    Events.Emit("library-total-refreshed", null);
                }
            }
            catch (Exception e) { Log.Error($"folder mtime sync failed: {e.Message}"); }
        });
    }

    /// <summary>
    /// Check every known folder in the current library by directory mtime. Dirty folders are
    /// synced in the background without touching unrelated views.
    /// </summary>
    static (FolderMtimeSyncResult, List<SyncedFileTask>) SyncDirtyFoldersByMtime(long generation)
    {
        var result = new FolderMtimeSyncResult();
        var tasks = new List<SyncedFileTask>();
        var queue = new Stack<(AFolder Folder, DateTimeOffset? Mtime, bool NeedsLivePhotoReindex)>();
        var albumAccessibility = new Dictionary<AlbumId, bool>();
        var pendingLivePhoto = FolderScanState.FoldersNeedingVersion(FolderScanState.LivePhotoPairing,
            FolderScanState.LivePhotoPairingVersion);

        foreach (var folder in AFolder.GetAll())
        {
            if (!SyncGenerationValid(generation)) return (new FolderMtimeSyncResult(), []);
            if (AlbumScanActive(folder.AlbumId)) continue;
            if (!albumAccessibility.TryGetValue(folder.AlbumId, out bool accessible))
            {
                try { accessible = DirectoryAccessible(Album.GetAlbumById(folder.AlbumId).Path); }
                catch { accessible = false; }
                albumAccessibility[folder.AlbumId] = accessible;
            }
            if (!accessible) continue;
            FileInfoData info;
            try { info = FileInfoData.Create(folder.Path); }
            catch (Exception e)
            {
                // A missing folder may have been renamed or moved; keep its metadata until an
                // explicit parent refresh can reconcile or remove it.
                if (!IsPathNotFound(e.Message)) Log.Error($"sync_dirty_folders_by_mtime: failed to stat {folder.Path} ({e.Message})");
                continue;
            }
            bool needsReindex = folder.Id is not { } fid || pendingLivePhoto.Contains(fid);
            if (info.Modified != folder.ModifiedAt || needsReindex) queue.Push((folder, info.Modified, needsReindex));
        }

        // Process in the same order as the Rust Vec::pop (last pushed first).
        while (queue.Count > 0)
        {
            var (folder, latestMtime, needsReindex) = queue.Pop();
            if (!SyncGenerationValid(generation)) return (new FolderMtimeSyncResult(), []);
            if (AlbumScanActive(folder.AlbumId) || AlbumRemovalPending(folder.AlbumId)) continue;
            lock (AlbumSyncLock(folder.AlbumId))
            {
                if (!SyncGenerationValid(generation) || AlbumScanActive(folder.AlbumId) || AlbumRemovalPending(folder.AlbumId)) continue;
                try { Album.GetAlbumById(folder.AlbumId); } catch { continue; }
                if (folder.Id is not { } folderId) continue;
                result.DirtyFolderCount++;

                var childScan = ScanNewChildFolders(folder.AlbumId, folder.Path, false);
                result.NewFolderCount += childScan.Folders.Count;
                result.DeletedFolderCount += childScan.DeletedFolderCount;
                result.FolderPathMigrations.AddRange(childScan.FolderPathMigrations);
                foreach (var child in childScan.Folders) queue.Push((child, null, true));

                var outcome = SyncFolderDirectFiles(folderId, folder.AlbumId, folder.Path, generation, needsReindex);
                result.NewFileCount += outcome.NewFileCount;
                result.UpdatedFileCount += outcome.UpdatedFileCount;
                result.DeletedFileCount += outcome.DeletedFileCount;
                result.RenameCount += outcome.RenameCount;
                tasks.AddRange(outcome.Tasks);

                var modifiedAt = latestMtime;
                if (modifiedAt is null)
                {
                    try { modifiedAt = FileInfoData.Create(folder.Path).Modified; } catch { }
                }
                try
                {
                    FolderSubfolderState.UpdateAfterScan(folder.AlbumId, [new FolderSubfolderState
                    {
                        Path = folder.Path, ModifiedAt = modifiedAt, HasSubfolders = childScan.HasSubfolders,
                    }]);
                }
                catch { }
            }
        }
        return (result, tasks);
    }

    sealed class ChildFolderScan
    {
        public List<AFolder> Folders = [];
        public List<string> ChildPaths = [];
        public bool HasSubfolders;
        public long DeletedFolderCount;
        public List<FolderPathMigration> FolderPathMigrations = [];
    }

    static ChildFolderScan ScanNewChildFolders(AlbumId albumId, string folderPath, bool reconcileRemovedChildren)
    {
        var album = Album.GetAlbumById(albumId);
        var scan = new ChildFolderScan();
        if (album.ExcludesPath(folderPath)) return scan;

        var seen = new HashSet<string>();
        foreach (var dir in new DirectoryInfo(folderPath).EnumerateDirectories())
        {
            if (IsHidden(dir)) continue;
            if (album.ExcludesPath(dir.FullName)) continue;
            scan.HasSubfolders = true;
            seen.Add(dir.FullName);
        }

        foreach (var childPath in seen)
        {
            if (AFolder.Fetch(childPath) is not null) continue;
            long? inode = null;
            try { inode = FileInfoData.Create(childPath).Inode is var i && i != 0 ? i : null; } catch { }
            if (AFolder.MigratePathByInode(albumId, childPath, inode) is { } oldPath)
                scan.FolderPathMigrations.Add(new FolderPathMigration { AlbumId = albumId, OldPath = oldPath, NewPath = childPath });
            if (AFolder.Fetch(childPath) is not null) continue;
            scan.Folders.Add(AFolder.AddToDb(albumId, childPath));
        }

        // Reconciliation is only needed for an explicit subfolder refresh.
        if (reconcileRemovedChildren)
            scan.DeletedFolderCount = AFolder.DeleteUnseenDirectChildren(albumId, folderPath, seen);
        scan.ChildPaths = seen.ToList();
        return scan;
    }

    static bool IsLivePhotoCandidateName(string name) =>
        AsciiLower(GetFileExtension(name) ?? "") is "heic" or "heif" or "hif" or "jpg" or "jpeg" or "mov";

    static FolderSyncOutcome SyncFolderDirectFiles(FolderId folderId, AlbumId albumId, string folderPath, long generation,
        bool fullLivePhotoReindex)
    {
        var album = Album.GetAlbumById(albumId);
        if (album.ExcludesPath(folderPath)) return new FolderSyncOutcome();
        var scanTime = ScanStamp.Now();
        var seenNames = new HashSet<string>();
        var seenInodes = new HashSet<ulong>();
        var outcome = new FolderSyncOutcome();
        var affectedNames = new HashSet<string>();

        // generation 0 = foreground, never cancels.
        bool IsCancelled() => generation != 0 && (!SyncGenerationValid(generation) || AlbumScanActive(albumId));

        // Map of stored inode -> (id, name) for rename detection, even when the old path is gone.
        var dbInodes = new Dictionary<ulong, (FileId Id, string Name)>();
        try
        {
            foreach (var f in AFile.GetFilesByFolderId(folderId))
                if (f.Id is { } id && f.Inode is > 0) dbInodes[(ulong)f.Inode.Value] = (id, f.Name);
        }
        catch { }

        foreach (var entry in WalkEntries(folderPath, minDepth: 1, maxDepth: 1))
        {
            if (entry.Error is { } err) throw new PhotoLibraryException(err.Message);
            if (entry.Info is not FileInfo fi) continue;
            var path = fi.FullName;
            var fileName = GetFileName(path);
            seenNames.Add(fileName);
            var fid = Inode(path);
            if (fid is { } seenId) seenInodes.Add(seenId);

            if (GetFileType(path) is not { } ftype) continue;
            if (!album.AllowsFileType(ftype) || SkipExcludedImage(album, path, ftype)) continue;

            (FileId Id, string Name)? renamed = null;
            if (fid is { } f0 && f0 > 0 && dbInodes.TryGetValue(f0, out var known) && known.Name != fileName) renamed = known;

            if (renamed is { } r)
            {
                if (IsCancelled()) return new FolderSyncOutcome();
                AFile? updated = null;
                try { updated = AFile.UpdateFileInfo(r.Id, path, scanTime); } catch { }
                if (updated is not null)
                {
                    outcome.RenameCount++;
                    if (IsLivePhotoCandidateName(fileName)) affectedNames.Add(fileName);
                    if (IsLivePhotoCandidateName(r.Name)) affectedNames.Add(r.Name);
                    if (ShouldProcessSyncedFile(updated, ftype, album.SmallImageFilter))
                        outcome.Tasks.Add(new SyncedFileTask(r.Id, path, ftype, (int)(updated.EOrientation ?? 1), albumId, false));
                }
            }
            else
            {
                if (IsCancelled()) return new FolderSyncOutcome();
                try
                {
                    var (file, status) = AFile.AddToDb(folderId, path, ftype, scanTime);
                    if (status == 1) outcome.NewFileCount++;
                    else if (status == 2) outcome.UpdatedFileCount++;
                    if (status is 1 or 2 && IsLivePhotoCandidateName(fileName)) affectedNames.Add(fileName);
                    if (ShouldProcessSyncedFile(file, ftype, album.SmallImageFilter) && file.Id is { } id)
                        outcome.Tasks.Add(new SyncedFileTask(id, path, ftype, (int)(file.EOrientation ?? 1), albumId, status == 2));
                }
                catch (Exception e)
                {
                    Log.Error($"sync_folder: failed to add file to DB: {path} ({e.Message})");
                }
            }
        }

        // Delete DB records that are truly gone (name not on disk AND file_id not seen).
        if (IsCancelled()) return new FolderSyncOutcome();
        album = Album.GetAlbumById(albumId);
        if (!DirectoryAccessible(album.Path) || !DirectoryAccessible(folderPath))
            throw new PhotoLibraryException($"Folder became inaccessible during sync: {folderPath}");
        try
        {
            foreach (var file in AFile.GetFilesByFolderId(folderId))
            {
                if (!file.AlbumVisible || seenNames.Contains(file.Name)) continue;
                if (file.Inode is > 0 && seenInodes.Contains((ulong)file.Inode.Value)) continue;
                if (file.Id is not { } id) continue;
                if (IsCancelled()) return new FolderSyncOutcome();
                try
                {
                    AFile.Delete(id);
                    outcome.DeletedFileCount++;
                    if (IsLivePhotoCandidateName(file.Name)) affectedNames.Add(file.Name);
                }
                catch { }
            }
        }
        catch { }

        if (fullLivePhotoReindex)
        {
            List<AFile> files;
            try { files = AFile.GetFilesByFolderId(folderId); }
            catch (Exception e) { throw new PhotoLibraryException($"Failed to load Live Photo reindex candidates for folder {folderPath}: {e.Message}"); }
            foreach (var f in files) if (IsLivePhotoCandidateName(f.Name)) affectedNames.Add(f.Name);
        }

        try
        {
            AFile.PairLivePhotosInFolder(folderId, affectedNames, fullLivePhotoReindex);
            if (fullLivePhotoReindex)
            {
                try { FolderScanState.MarkCompleted(folderId, FolderScanState.LivePhotoPairing, FolderScanState.LivePhotoPairingVersion); }
                catch (Exception e) { throw new PhotoLibraryException($"Failed to mark Live Photo reindex complete for folder {folderPath}: {e.Message}"); }
            }
        }
        catch (PhotoLibraryException e) when (e.Message.StartsWith("Failed to mark")) { throw; }
        catch (Exception e)
        {
            if (fullLivePhotoReindex) throw new PhotoLibraryException($"Failed to complete Live Photo reindex for folder {folderPath}: {e.Message}");
            Log.Error($"Failed to pair Live Photos in folder {folderPath}: {e.Message}");
        }
        return outcome;
    }

    static void PairLivePhotosAfterAlbumIndex(AlbumId albumId)
    {
        foreach (var folder in AFolder.GetAll().Where(f => f.AlbumId == albumId))
        {
            var folderId = folder.Id ?? throw new PhotoLibraryException($"Folder has no id: {folder.Path}");
            // A Live Photo always has a MOV companion; skip ordinary folders cheaply.
            var (hasMov, hasPairs) = AFile.LivePhotoFolderState(folderId);
            if (!hasMov)
            {
                if (hasPairs) AFile.ClearLivePhotoPairsInFolder(folderId);
                continue;
            }
            var affected = AFile.GetFilesByFolderId(folderId).Where(f => IsLivePhotoCandidateName(f.Name))
                .Select(f => f.Name).ToHashSet();
            bool refresh = FolderScanState.NeedsVersion(folderId, FolderScanState.LivePhotoPairing, FolderScanState.LivePhotoPairingVersion);
            AFile.PairLivePhotosInFolder(folderId, affected, refresh);
            FolderScanState.MarkCompleted(folderId, FolderScanState.LivePhotoPairing, FolderScanState.LivePhotoPairingVersion);
        }
    }

    /// <summary>RAW+JPEG pairing is derived from the complete folder index, like Live Photo pairing.</summary>
    static void ReconcileRawJpegPairsAfterAlbumIndex(AlbumId albumId, bool groupRawJpegPairs)
    {
        if (!groupRawJpegPairs)
        {
            AFile.ClearRawJpegPairsInAlbum(albumId);
            return;
        }
        foreach (var folder in AFolder.GetAll().Where(f => f.AlbumId == albumId))
            AFile.PairRawJpegInFolder(folder.Id ?? throw new PhotoLibraryException($"Folder has no id: {folder.Path}"));
    }

    /// <summary>Sync a single folder whose mtime changed; schedules thumbnail/embedding work.</summary>
    public static FolderMtimeSyncResult SyncSingleFolder(AlbumId albumId, FolderId folderId, string folderPath, bool groupRawJpegPairs)
    {
        // A complete album scan owns reconciliation for this album.
        if (AlbumScanActive(albumId) || AlbumRemovalPending(albumId)) return new FolderMtimeSyncResult();
        lock (AlbumSyncLock(albumId))
        {
            if (AlbumScanActive(albumId) || AlbumRemovalPending(albumId)) return new FolderMtimeSyncResult();
            var album = Album.GetAlbumById(albumId);
            if (!DirectoryAccessible(album.Path)) throw new PhotoLibraryException($"Album folder is not accessible: {album.Path}");

            FileInfoData info;
            try { info = FileInfoData.Create(folderPath); }
            catch (Exception e)
            {
                // Keep missing folders until an explicit parent refresh can reconcile them.
                if (IsPathNotFound(e.Message)) return new FolderMtimeSyncResult();
                throw;
            }
            var folder = AFolder.Fetch(folderPath) ?? throw new PhotoLibraryException($"Folder not found: {folderPath}");
            var resolvedId = folder.Id ?? throw new PhotoLibraryException($"Folder has no id: {folderPath}");
            if (resolvedId != folderId)
                Log.Error($"sync_single_folder: using DB folder id {resolvedId} for path {folderPath} instead of stale id {folderId}");
            if (folder.AlbumId != albumId)
                throw new PhotoLibraryException($"Folder album_id mismatch: expected {albumId}, found {folder.AlbumId}");

            var childScan = ScanNewChildFolders(albumId, folderPath, false);
            long newFolderCount = childScan.Folders.Count;
            bool needsReindex = FolderScanState.NeedsVersion(resolvedId, FolderScanState.LivePhotoPairing, FolderScanState.LivePhotoPairingVersion);

            if (info.Modified == folder.ModifiedAt && !needsReindex)
            {
                // An unchanged mtime-driven sync still reconciles the existing pair state.
                bool rawPairingChanged = groupRawJpegPairs
                    ? AFile.PairRawJpegInFolder(resolvedId) > 0
                    : AFile.ClearRawJpegPairsInFolder(resolvedId) > 0;
                bool layoutChanged = newFolderCount > 0 || childScan.DeletedFolderCount > 0;
                try
                {
                    FolderSubfolderState.UpdateAfterScan(albumId, [new FolderSubfolderState
                    {
                        Path = folderPath, ModifiedAt = info.Modified, HasSubfolders = childScan.HasSubfolders,
                    }]);
                }
                catch { }
                return new FolderMtimeSyncResult
                {
                    DirtyFolderCount = rawPairingChanged || layoutChanged ? 1 : 0,
                    NewFolderCount = newFolderCount,
                    DeletedFolderCount = childScan.DeletedFolderCount,
                    FolderPathMigrations = childScan.FolderPathMigrations,
                };
            }

            var outcome = SyncFolderDirectFiles(resolvedId, albumId, folderPath, 0, needsReindex);
            if (groupRawJpegPairs) AFile.PairRawJpegInFolder(resolvedId);
            else AFile.ClearRawJpegPairsInFolder(resolvedId);
            foreach (var task in outcome.Tasks) ScheduleSyncedFileProcessing(task);

            try
            {
                FolderSubfolderState.UpdateAfterScan(albumId, [new FolderSubfolderState
                {
                    Path = folderPath, ModifiedAt = info.Modified, HasSubfolders = childScan.HasSubfolders,
                }]);
            }
            catch { }

            return new FolderMtimeSyncResult
            {
                DirtyFolderCount = 1,
                NewFolderCount = newFolderCount,
                NewFileCount = outcome.NewFileCount,
                UpdatedFileCount = outcome.UpdatedFileCount,
                DeletedFileCount = outcome.DeletedFileCount,
                RenameCount = outcome.RenameCount,
                DeletedFolderCount = childScan.DeletedFolderCount,
                FolderPathMigrations = childScan.FolderPathMigrations,
            };
        }
    }

    /// <summary>Recursively reconcile the folder hierarchy below a folder without touching files.</summary>
    public static List<FolderPathMigration> RefreshAlbumSubfolders(AlbumId albumId, string folderPath)
    {
        if (AlbumScanActive(albumId)) throw new PhotoLibraryException("Album scan is already in progress.");
        if (AlbumRemovalPending(albumId)) throw new PhotoLibraryException("Album is being removed.");
        lock (AlbumSyncLock(albumId))
        {
            if (AlbumScanActive(albumId) || AlbumRemovalPending(albumId))
                throw new PhotoLibraryException("Album is unavailable for subfolder refresh.");
            var folder = AFolder.Fetch(folderPath) ?? throw new PhotoLibraryException($"Folder not found: {folderPath}");
            if (folder.AlbumId != albumId) throw new PhotoLibraryException($"Folder does not belong to album: {folderPath}");
            if (!DirectoryAccessible(folderPath)) throw new PhotoLibraryException($"Folder is not accessible: {folderPath}");

            var pending = new Stack<string>();
            pending.Push(folderPath);
            var migrations = new List<FolderPathMigration>();
            var flags = new List<(string, bool)>();
            while (pending.Count > 0)
            {
                var path = pending.Pop();
                var scan = ScanNewChildFolders(albumId, path, true);
                migrations.AddRange(scan.FolderPathMigrations);
                flags.Add((path, scan.HasSubfolders));
                foreach (var child in scan.ChildPaths) pending.Push(child);
            }
            FolderSubfolderState.UpdateSubfolderFlags(albumId, flags);
            return migrations;
        }
    }

    static bool ShouldProcessSyncedFile(AFile file, long fileType, long threshold)
    {
        if (!file.AlbumVisible || DimensionsExcluded(fileType, file.Width ?? 0, file.Height ?? 0, threshold)) return false;
        if (!(file.HasThumbnail ?? false)) return true;
        return fileType is 1 or 3 && !(file.HasEmbedding ?? false);
    }

    static void ScheduleSyncedFileProcessing(SyncedFileTask task)
    {
        _ = Task.Run(() =>
        {
            if (AlbumRemovalPending(task.AlbumId)) return;
            AThumb? thumb = null;
            try
            {
                lock (AlbumSyncLock(task.AlbumId))
                {
                    if (AlbumRemovalPending(task.AlbumId)) return;
                    try { Album.GetAlbumById(task.AlbumId); } catch { return; }
                    if (!AFile.IsAlbumVisible(task.FileId)) return;
                    thumb = AThumb.GetOrCreateThumb(task.FileId, task.FilePath, task.FileType, task.Orientation,
                        FolderSyncThumbnailSize, false, false, null, null);
                }
            }
            catch { return; }
            if (thumb is null || AlbumRemovalPending(task.AlbumId)) return;

            Events.Emit("thumbnail_ready", new Dictionary<string, object?>
            {
                ["album_id"] = task.AlbumId,
                ["file_ids"] = new[] { task.FileId },
                ["invalidate"] = task.InvalidateThumbnail,
            });

            if (task.FileType is not (1 or 3)) return;
            try
            {
                lock (AlbumSyncLock(task.AlbumId))
                {
                    if (AlbumRemovalPending(task.AlbumId)) return;
                    try { Album.GetAlbumById(task.AlbumId); } catch { return; }
                    bool visible;
                    try { visible = AFile.IsAlbumVisible(task.FileId); } catch { visible = false; }
                    if (!visible) return;
                    try
                    {
                        AFile.GenerateEmbedding(task.FileId);
                        SubjectIndexer.Schedule();
                    }
                    catch (Exception e) { Log.Error($"Failed to generate embedding for {task.FilePath}: {e.Message}"); }
                }
            }
            catch { }
        });
    }

    static bool DimensionsExcluded(long fileType, long width, long height, long threshold) =>
        threshold is 160 or 320 or 640 && fileType is 1 or 3 && width > 0 && height > 0 && width < threshold && height < threshold;

    sealed record CachedFilterDimensions(long Size, DateTime Modified, (long W, long H)? Dimensions);

    static readonly object FilterCacheLock = new();
    static readonly Dictionary<string, CachedFilterDimensions> FilterCache = [];
    static readonly Queue<string> FilterCacheOrder = new();
    static long _filterCacheBytes;

    /// <summary>Header-read dimension cache (32 MiB FIFO), invalidated by size and mtime.</summary>
    static (long W, long H)? FilterImageDimensions(string path, long fileType)
    {
        FileInfo fi;
        try
        {
            fi = new FileInfo(path);
            if (!fi.Exists) return null;
        }
        catch { return null; }
        long size = fi.Length;
        var modified = fi.LastWriteTimeUtc;
        lock (FilterCacheLock)
        {
            if (FilterCache.TryGetValue(path, out var entry) && entry.Size == size && entry.Modified == modified)
                return entry.Dimensions;
        }
        // Never hold the cache lock during disk reads.
        (long, long)? dims = null;
        try
        {
            var (w, h) = fileType == 3 ? ImageUtil.GetRawDimensions(path) : ImageUtil.GetImageDimensions(path);
            dims = (w, h);
        }
        catch { }
        lock (FilterCacheLock)
        {
            if (!FilterCache.ContainsKey(path))
            {
                _filterCacheBytes += path.Length + 192;
                FilterCacheOrder.Enqueue(path);
            }
            FilterCache[path] = new CachedFilterDimensions(size, modified, dims);
            while (_filterCacheBytes > 32 * 1024 * 1024 && FilterCacheOrder.TryDequeue(out var oldest))
            {
                FilterCache.Remove(oldest);
                _filterCacheBytes = Math.Max(0, _filterCacheBytes - (oldest.Length + 192));
            }
        }
        return dims;
    }

    /// <summary>Unknown dimensions fail open; video is never excluded by image dimensions.</summary>
    static (long W, long H)? ExcludedImageDimensions(string path, long fileType, long threshold)
    {
        if (threshold is not (160 or 320 or 640) || fileType is not (1 or 3)) return null;
        if (FilterImageDimensions(path, fileType) is not { } d) return null;
        return DimensionsExcluded(fileType, d.W, d.H, threshold) ? d : null;
    }

    static bool SkipExcludedImage(Album album, string path, long fileType)
    {
        if (ExcludedImageDimensions(path, fileType, album.SmallImageFilter) is { } d)
        {
            // Do not insert new excluded files; keep ratings/tags of indexed ones up to date.
            AFile.RetainExcludedImage(album.Id ?? throw new PhotoLibraryException("Album has no id"), path, d.W, d.H);
            return true;
        }
        return false;
    }

    public readonly record struct FolderCounts(long Folders, long Images, long ImageSize, long Videos, long VideoSize,
        long ScanFiles, long ScanSize);

    public static FolderCounts CountFolderFiles(string path) => CountFolderFilesFiltered(path, 7, [], 0);

    public static FolderCounts CountFolderFilesFiltered(string path, long fileTypes, List<string> excludedFolders, long smallImageFilter) =>
        CountFolderFilesCancellable(path, fileTypes, excludedFolders, smallImageFilter, () => false) ?? default;

    static FolderCounts? CountFolderFilesCancellable(string path, long fileTypes, List<string> excludedFolders,
        long smallImageFilter, Func<bool> isCancelled)
    {
        long folders = 0, images = 0, imageSize = 0, videos = 0, videoSize = 0, scanFiles = 0, scanSize = 0;
        foreach (var entry in Walk(path, e => !Album.PathIsExcluded(path, excludedFolders, e.FullName)))
        {
            if (isCancelled()) return null;
            if (entry is DirectoryInfo) { folders++; continue; }
            if (entry is not FileInfo fi) continue;
            var kind = GetFileType(fi.FullName);
            long bit = kind switch { 1 => 1, 2 => 2, 3 => 4, _ => 0 };
            if (bit != 0 && (fileTypes & bit) == 0) continue;
            if (kind is { } k && ExcludedImageDimensions(fi.FullName, k, smallImageFilter) is not null) continue;
            long size;
            try { size = fi.Length; } catch { size = 0; }
            if (!IsIgnoredScanSidecar(fi.FullName)) { scanFiles++; scanSize += size; }
            switch (kind)
            {
                case 1 or 3: images++; imageSize += size; break;
                case 2: videos++; videoSize += size; break;
            }
        }
        if (isCancelled()) return null;
        return new FolderCounts(folders, images, imageSize, videos, videoSize, scanFiles, scanSize);
    }

    static bool IsIgnoredScanSidecar(string path) => AsciiLower(GetFileExtension(path) ?? "") is "xmp" or "aae";

    // ------------------------------------------------------------------------------------
    // Folder listing (browse a single folder, syncing it into the DB)
    // ------------------------------------------------------------------------------------

    /// <summary>All files in a folder (not sub-folders). Returns (files, new_count, updated_count).</summary>
    public static (List<AFile> Files, long NewCount, long UpdatedCount) GetFolderFiles(long fileType, long sortType,
        long sortOrder, FolderId folderId, string folderPath, bool fromDbOnly)
    {
        static bool MatchesFilter(long filter, long ft)
        {
            if (filter <= 0) return true;
            long bit = ft switch { 1 => 1, 2 => 2, 3 => 4, _ => 0 };
            return bit > 0 && (filter & bit) == bit;
        }

        long newCount = 0, updatedCount = 0;
        AFolder? folder;
        try { folder = AFolder.Fetch(folderPath); } catch { folder = null; }
        if (folder is null || AlbumRemovalPending(folder.AlbumId)) return ([], 0, 0);
        Album album;
        try { album = Album.GetAlbumById(folder.AlbumId); } catch { return ([], 0, 0); }
        if (album.ExcludesPath(folderPath)) return ([], 0, 0);

        List<AFile> files;
        lock (AlbumSyncLock(folder.AlbumId))
        {
            AFolder? current;
            try { current = AFolder.Fetch(folderPath); } catch { current = null; }
            if (current is null || AlbumRemovalPending(current.AlbumId)) return ([], 0, 0);
            var resolvedId = current.Id ?? folderId;
            if (resolvedId != folderId)
                Log.Error($"get_folder_files: using folder id {resolvedId} from DB for path {folderPath} instead of stale id {folderId}");

            if (fromDbOnly)
            {
                try { files = AFile.GetFilesByFolderId(resolvedId); }
                catch (Exception e)
                {
                    Log.Error($"Failed to get files from DB: {e.Message}");
                    files = [];
                }
            }
            else
            {
                files = [];
                foreach (var entry in Walk(folderPath, minDepth: 1, maxDepth: 1))
                {
                    if (entry is not FileInfo fi) continue;
                    var path = fi.FullName;
                    if (GetFileType(path) is not { } ftype) continue;
                    if (!album.AllowsFileType(ftype)) continue;
                    try
                    {
                        if (SkipExcludedImage(album, path, ftype)) continue;
                    }
                    catch (Exception e)
                    {
                        Log.Error($"Failed to retain excluded image: {e.Message}");
                        continue;
                    }
                    try
                    {
                        var (file, status) = AFile.AddToDb(resolvedId, path, ftype, ScanStamp.Now());
                        if (status == 1) newCount++;
                        else if (status == 2) updatedCount++;
                        if (MatchesFilter(fileType, ftype)) files.Add(file);
                    }
                    catch (Exception e)
                    {
                        Log.Error($"Failed to add file to DB: {path} ({e.Message})");
                    }
                }
            }
        }

        files.RemoveAll(f => !album.AllowsFileType(f.FileType ?? 0));
        files.RemoveAll(f =>
        {
            if (f.FileType == 2) return false;
            long threshold = album.SmallImageFilter;
            long w = f.Width ?? 0, h = f.Height ?? 0;
            return !(w == 0 || h == 0 || w >= threshold || h >= threshold);
        });
        var companionIds = files.Where(f => f.LivePhotoVideoId is not null).Select(f => f.LivePhotoVideoId!.Value).ToHashSet();
        if (companionIds.Count > 0) files.RemoveAll(f => f.Id is { } id && companionIds.Contains(id));
        files.RemoveAll(f => !MatchesFilter(fileType, f.FileType ?? 0));

        Comparison<AFile> cmp = sortType switch
        {
            1 => (a, b) => Nullable.Compare(a.CreatedAt, b.CreatedAt),
            2 => (a, b) => Nullable.Compare(a.ModifiedAt, b.ModifiedAt),
            3 => (a, b) => string.CompareOrdinal(NaturalSortKey(a.Name.ToLowerInvariant()), NaturalSortKey(b.Name.ToLowerInvariant())),
            4 => (a, b) => a.Size.CompareTo(b.Size),
            5 => (a, b) => a.Width == b.Width ? Nullable.Compare(a.Height, b.Height) : Nullable.Compare(a.Width, b.Width),
            6 => (a, b) => Nullable.Compare(a.Duration, b.Duration),
            9 => (a, b) => Nullable.Compare(a.Id, b.Id),
            _ => (a, b) => Nullable.Compare(a.TakenDate, b.TakenDate),
        };
        StableSort(files, sortOrder == 1 ? (a, b) => cmp(b, a) : cmp);
        return (files, newCount, updatedCount);
    }

    // ------------------------------------------------------------------------------------
    // Album indexing
    // ------------------------------------------------------------------------------------

    sealed record ThumbnailTask(FileId FileId, string FilePath, long FileType, int Orientation, int ThumbnailSize,
        bool PreferEmbeddedRaw, long FileSize, TimeSpan? Duration, bool IsHeavy, bool ProcessedAlreadyReady, bool ForceRegenerate);

    sealed record FileIndexOutcome(bool Excluded, ThumbnailTask? Task, bool ProcessedImmediately, bool SearchReadyImmediately);

    sealed class ProcessingBudget
    {
        public readonly SemaphoreSlim NormalThumb, HeavyThumb, Embedding;
        public ProcessingBudget()
        {
            int cores = Environment.ProcessorCount;
            int total = Math.Max((int)Math.Floor(cores * 0.7), 1);
            int heavy = Math.Min(cores <= 8 ? 1 : 2, total);
            int normal = Math.Max(total - heavy, 1);
            NormalThumb = new SemaphoreSlim(normal);
            HeavyThumb = new SemaphoreSlim(heavy);
            Embedding = new SemaphoreSlim(1);
        }
    }

    sealed class ProgressSnapshot
    {
        public long Discovered, Processed, SearchReady, Total, SearchTotal, CurrentSize, Skipped, SkippedSize,
            Failed, FailedSize, ScanTotal, ScanTotalSize;

        public string Phase() =>
            Discovered < Total ? "discovering"
            : Processed < Total ? "preparing_previews"
            : SearchReady < SearchTotal ? "preparing_search"
            : "complete";

        public ProgressSnapshot Clone() => (ProgressSnapshot)MemberwiseClone();

        public IndexProgressPayload ToPayload(AlbumId albumId) => new()
        {
            AlbumId = albumId, Phase = Phase(), Current = Processed, Discovered = Discovered, Processed = Processed,
            SearchReady = SearchReady, Total = Total, SearchTotal = SearchTotal, CurrentSize = CurrentSize,
            Skipped = Skipped, SkippedSize = SkippedSize, Failed = Failed, FailedSize = FailedSize,
            ScanTotal = ScanTotal, ScanTotalSize = ScanTotalSize,
        };
    }

    sealed class ProgressTracker(AlbumId albumId, ProgressSnapshot snapshot)
    {
        public readonly AlbumId AlbumId = albumId;
        public readonly ProgressSnapshot Snapshot = snapshot;
        readonly TimeSpan _flushInterval = TimeSpan.FromMilliseconds(150);
        DateTime? _lastEmitAt;
        string _lastPhase = snapshot.Phase();

        public void Modify(Action<ProgressSnapshot> mutate)
        {
            lock (this)
            {
                mutate(Snapshot);
                var now = DateTime.UtcNow;
                var phase = Snapshot.Phase();
                if (_lastEmitAt is null || now - _lastEmitAt >= _flushInterval || phase != _lastPhase) EmitNowLocked();
            }
        }

        public void EmitNow() { lock (this) EmitNowLocked(); }

        void EmitNowLocked()
        {
            Events.Emit("index_progress", Snapshot.ToPayload(AlbumId));
            _lastEmitAt = DateTime.UtcNow;
            _lastPhase = Snapshot.Phase();
        }

        public T Read<T>(Func<ProgressSnapshot, T> read) { lock (this) return read(Snapshot); }
    }

    static bool ShouldUseHeavyLane(long fileType, string filePath, long fileSize, long width, long height)
    {
        if (fileType is 2 or 3) return true;
        if (ImageUtil.IsFfmpegBackedImagePath(filePath)) return true;
        if (GetFileExtension(filePath) is { } ext)
            return AsciiLower(ext) is "heic" or "heif" or "tif" or "tiff" or "jxl";
        if (fileSize >= 50L * 1024 * 1024) return true;
        long pixels = width * height;
        return pixels >= 40_000_000 || width >= 8000 || height >= 8000;
    }

    static FileIndexOutcome? IndexSingleFile(string albumPath, AlbumId albumId, string path, long ftype, int thumbnailSize,
        bool preferEmbeddedRaw, ScanStamp lastScanTime, long smallImageFilter)
    {
        try
        {
            var parent = PathUtil.Parent(path) ?? albumPath;
            var folder = AFolder.AddToDb(albumId, parent);
            if (folder.Id is not { } folderId)
            {
                Log.Error($"Indexed folder has no id, skipping file: {parent}");
                return null;
            }
            var (file, _) = AFile.AddToDb(folderId, path, ftype, lastScanTime);
            if (DimensionsExcluded(ftype, file.Width ?? 0, file.Height ?? 0, smallImageFilter))
                return new FileIndexOutcome(true, null, false, false);
            if (file.Id is not { } fileId)
            {
                Log.Error($"Indexed file has no id, skipping follow-up tasks: {path}");
                return null;
            }
            bool hasThumbnail = file.HasThumbnail ?? false;
            bool needsRegen = hasThumbnail && AThumb.NeedsThumbnailRegeneration(fileId, thumbnailSize, preferEmbeddedRaw);
            bool thumbReady = hasThumbnail && !needsRegen;
            bool hasEmbedding = file.HasEmbedding ?? false;
            bool processedNow = thumbReady;
            bool searchReadyNow = ftype is 1 or 3 && thumbReady && hasEmbedding;
            bool fullyIndexed = ftype switch { 1 or 3 => searchReadyNow, 2 => processedNow, _ => false };

            ThumbnailTask? task = fullyIndexed ? null : new ThumbnailTask(fileId, path, ftype, (int)(file.EOrientation ?? 1),
                thumbnailSize, preferEmbeddedRaw, Math.Max(file.Size, 0), file.Duration,
                ShouldUseHeavyLane(ftype, path, Math.Max(file.Size, 0), file.Width ?? 0, file.Height ?? 0),
                thumbReady, needsRegen);
            return new FileIndexOutcome(false, task, processedNow, searchReadyNow);
        }
        catch (Exception e)
        {
            Log.Error($"Failed while indexing file, skipping: {path} ({e.Message})");
            return null;
        }
    }

    static async Task ProcessThumbnailTask(ThumbnailTask task, ProcessingBudget budget, ProgressTracker tracker, CancellationToken ct)
    {
        var sem = task.IsHeavy ? budget.HeavyThumb : budget.NormalThumb;
        await sem.WaitAsync(ct);
        bool thumbOk;
        try
        {
            thumbOk = await Task.Run(() =>
            {
                try
                {
                    var thumb = AThumb.GetOrCreateThumb(task.FileId, task.FilePath, task.FileType, task.Orientation,
                        task.ThumbnailSize, task.PreferEmbeddedRaw, task.ForceRegenerate, task.Duration, null);
                    return thumb is { ErrorCode: 0 };
                }
                catch (Exception e)
                {
                    Log.Error($"Failed to generate thumb for {task.FilePath}: {e.Message}");
                    return false;
                }
            }, CancellationToken.None);
        }
        finally { sem.Release(); }

        // A preview failure must not be counted as a scan failure.
        if (!thumbOk) return;

        Events.Emit("thumbnail_ready", new Dictionary<string, object?>
        {
            ["album_id"] = tracker.AlbumId,
            ["file_ids"] = new[] { task.FileId },
            ["invalidate"] = task.ForceRegenerate,
        });

        if (!task.ProcessedAlreadyReady) tracker.Modify(s => s.Processed++);
        if (task.FileType is not (1 or 3)) return;

        await budget.Embedding.WaitAsync(ct);
        bool embeddingOk;
        try
        {
            embeddingOk = await Task.Run(() =>
            {
                try
                {
                    AFile.GenerateEmbedding(task.FileId);
                    return true;
                }
                catch (Exception e)
                {
                    Log.Error($"Failed to generate embedding for {task.FilePath}: {e.Message}");
                    return false;
                }
            }, CancellationToken.None);
        }
        finally { budget.Embedding.Release(); }

        // Embedding is supplementary; the file remains indexed and visible either way.
        if (embeddingOk)
        {
            tracker.Modify(s => s.SearchReady++);
            SubjectIndexer.Schedule();
        }
    }

    /// <summary>Index an album: discover files, create thumbnails and embeddings, then sweep stale rows.</summary>
    public static async Task IndexAlbumWorker(ConcurrentDictionary<AlbumId, bool> cancellation, AlbumId albumId, int thumbnailSize,
        bool preferEmbeddedRaw, string? skipFilePath, bool groupRawJpegPairs)
    {
        using var scanGuard = new AlbumScanGuard(albumId);
        var scanStart = System.Diagnostics.Stopwatch.StartNew();
        var currentScanTime = ScanStamp.Now();
        var budget = new ProcessingBudget();
        var album = Album.GetAlbumById(albumId);
        long previousIndexed = Math.Max(album.Indexed ?? 0, 0);
        long previousTotal = Math.Max(album.Total ?? 0, 0);
        bool Cancelled() => cancellation.TryGetValue(albumId, out var c) && c;

        if (!DirectoryAccessible(album.Path))
        {
            Events.Emit("index_finished", new IndexFinishedPayload
            {
                AlbumId = albumId, Phase = "complete", Indexed = previousIndexed, Processed = previousIndexed,
                SearchReady = previousIndexed, Total = previousTotal, SearchTotal = previousTotal, Failed = 1,
                ScanTotal = previousTotal,
            });
            return;
        }

        // Never persist a partial pre-count when cancellation interrupts traversal.
        var counts = CountFolderFilesCancellable(album.Path, album.FileTypes, album.ExcludedFolders, album.SmallImageFilter, Cancelled);
        if (counts is not { } c)
        {
            Events.Emit("index_finished", new IndexFinishedPayload
            {
                AlbumId = albumId, Phase = "discovering", Indexed = previousIndexed, Processed = previousIndexed,
                SearchReady = previousIndexed, Total = previousTotal, SearchTotal = previousTotal,
                Skipped = album.SkippedCount ?? 0, SkippedSize = album.SkippedSize ?? 0,
                Failed = album.FailedCount ?? 0, FailedSize = album.FailedSize ?? 0, ScanTotal = previousTotal,
            });
            return;
        }
        long totalFiles = c.Images + c.Videos;
        long searchTotal = c.Images;

        // Resume only when totals match and the previous indexed value is a valid in-progress value.
        long resumeFrom = previousTotal == totalFiles && previousIndexed > 0 && previousIndexed < totalFiles ? previousIndexed : 0;

        var tracker = new ProgressTracker(albumId, new ProgressSnapshot
        {
            Discovered = resumeFrom, Total = totalFiles, SearchTotal = searchTotal, ScanTotal = c.ScanFiles, ScanTotalSize = c.ScanSize,
        });
        tracker.EmitNow();
        try { Album.UpdateProgress(albumId, 0, totalFiles); } catch { }

        bool isCancelled = false, traversalFailed = false;
        long traversedCount = 0;
        var subfolderStates = new List<FolderSubfolderState>();
        var dirStack = new List<int>();
        var tasks = new List<Task>();
        using var cts = new CancellationTokenSource();

        foreach (var entry in WalkEntries(album.Path, e => !album.ExcludesPath(e.FullName)))
        {
            if (Cancelled())
            {
                Log.Info($"Indexing cancelled for album {albumId}");
                isCancelled = true;
                cts.Cancel();
                break;
            }
            if (entry.Error is { } error)
            {
                Log.Error($"Album traversal failed for {album.Path}: {error.Message}");
                traversalFailed = true;
                cts.Cancel();
                break;
            }

            if (entry.Info is DirectoryInfo dir)
            {
                var dirPath = dir.FullName;
                var modifiedAt = ToTimestamp(dir.LastWriteTimeUtc);
                var createdAt = ToTimestamp(dir.CreationTimeUtc);
                long? inode = Inode(dirPath) is { } ino && ino != 0 ? (long)ino : null;
                AFolder.MigratePathByInode(albumId, dirPath, inode);
                if (dirStack.Count > entry.Depth) dirStack.RemoveRange(entry.Depth, dirStack.Count - entry.Depth);
                if (dirStack.Count > 0) subfolderStates[dirStack[^1]].HasSubfolders = true;
                dirStack.Add(subfolderStates.Count);
                subfolderStates.Add(new FolderSubfolderState
                {
                    Path = dir.Depth0Path(album.Path, entry.Depth), CreatedAt = createdAt, ModifiedAt = modifiedAt, Inode = inode,
                });
            }

            if (entry.Info is not FileInfo fi) continue;
            var path = fi.FullName;
            if (GetFileType(path) is { } ftype)
            {
                if (!album.AllowsFileType(ftype) || SkipExcludedImage(album, path, ftype)) continue;
                // Resume mode: skip the already-indexed prefix.
                if (traversedCount < resumeFrom)
                {
                    traversedCount++;
                    continue;
                }

                // Persist the current file pointer for post-crash diagnosis.
                WriteIndexTrace(albumId, path);

                if (skipFilePath == path)
                {
                    Log.Error($"Skipping suspected problematic file during recovered indexing: {path}");
                    long size = SafeLength(fi);
                    tracker.Modify(s => { s.Discovered++; s.Failed++; s.FailedSize += size; s.CurrentSize += size; });
                    traversedCount++;
                    continue;
                }

                var outcome = IndexSingleFile(album.Path, albumId, path, ftype, thumbnailSize, preferEmbeddedRaw,
                    currentScanTime, album.SmallImageFilter);
                if (outcome is not null)
                {
                    long fileSize = outcome.Task?.FileSize ?? SafeLength(fi);
                    if (outcome.Excluded)
                    {
                        // Some formats reveal dimensions only while reading metadata.
                        tracker.Modify(s =>
                        {
                            s.Total = Math.Max(s.Total - 1, 0);
                            s.SearchTotal = Math.Max(s.SearchTotal - 1, 0);
                            s.ScanTotal = Math.Max(s.ScanTotal - 1, 0);
                            s.ScanTotalSize = Math.Max(s.ScanTotalSize - fileSize, 0);
                        });
                        traversedCount++;
                        continue;
                    }
                    if (outcome.Task is { } task)
                    {
                        var token = cts.Token;
                        tasks.Add(Task.Run(async () =>
                        {
                            try { await ProcessThumbnailTask(task, budget, tracker, token); }
                            catch (OperationCanceledException) { }
                            catch (Exception e) { Log.Error($"Processing task failed: {e.Message}"); }
                        }));
                    }
                    tracker.Modify(s =>
                    {
                        s.Discovered++;
                        s.CurrentSize += fileSize;
                        if (outcome.ProcessedImmediately) s.Processed++;
                        if (outcome.SearchReadyImmediately) s.SearchReady++;
                    });
                    var (processedNow, discoveredNow, totalNow) = tracker.Read(s => (s.Processed, s.Discovered, s.Total));
                    if (discoveredNow % 50 == 0 || processedNow % 50 == 0)
                    {
                        try { Album.UpdateProgress(albumId, processedNow, totalNow); } catch { }
                    }
                }
                else
                {
                    long size = SafeLength(fi);
                    tracker.Modify(s => { s.Discovered++; s.Failed++; s.FailedSize += size; s.CurrentSize += size; });
                }
                traversedCount++;
            }
            else if (!IsIgnoredScanSidecar(path))
            {
                long size = SafeLength(fi);
                tracker.Modify(s => { s.Skipped++; s.SkippedSize += size; s.CurrentSize += size; });
            }
        }

        try { await Task.WhenAll(tasks); } catch { }

        tracker.EmitNow();
        var final = tracker.Read(s => s.Clone());
        bool scanFailed = traversalFailed || !DirectoryAccessible(album.Path);
        bool scanComplete = !isCancelled && !scanFailed;
        if (scanComplete)
        {
            try { Album.UpdateProgress(albumId, final.Processed, final.Total); } catch { }
        }
        else if (scanFailed)
        {
            final.Failed++;
            try { Album.UpdateProgress(albumId, previousIndexed, previousTotal); } catch { }
        }

        ClearIndexTrace();

        long mergedCount = 0, mergedSize = 0;
        if (scanComplete)
        {
            try { AFolder.EnsureSubfolderStates(albumId, subfolderStates); }
            catch (Exception e) { Log.Error($"Failed to persist folder subfolder states for album {albumId}: {e.Message}"); }
            try { AFolder.DeleteUnseenInAlbum(albumId, subfolderStates); }
            catch (Exception e) { Log.Error($"Failed to remove stale folders from album {albumId}: {e.Message}"); }

            Log.Info($"Cleaning up removed files from DB for album {albumId}");
            int deleted = 0;
            try { deleted = AFile.DeleteUnseenInAlbum(albumId, currentScanTime); } catch { }
            if (deleted > 0) Log.Info($"Deleted {deleted} stale records from DB.");

            try { PairLivePhotosAfterAlbumIndex(albumId); }
            catch (Exception e) { Log.Error($"Failed to pair Live Photos after indexing album {albumId}: {e.Message}"); }
            try { ReconcileRawJpegPairsAfterAlbumIndex(albumId, groupRawJpegPairs); }
            catch (Exception e) { Log.Error($"Failed to pair RAW+JPEG files after indexing album {albumId}: {e.Message}"); }

            try { (mergedCount, mergedSize) = Album.MergedFileStatsInAlbum(albumId); } catch { }

            // Update last scan time and totals only after a complete traversal.
            try { Album.UpdateLastScanTime(albumId, currentScanTime); } catch { }
            try
            {
                Album.UpdateLastScanResults(albumId, final.Skipped, final.SkippedSize, final.Failed, final.FailedSize,
                    mergedCount, mergedSize);
            }
            catch { }
            try { Album.RecountAlbum(albumId); } catch { }
            // Align indexed with total so the next scan does not resume from a milestone value.
            try
            {
                var updated = Album.GetAlbumById(albumId);
                long total = updated.Total ?? 0;
                Album.UpdateProgress(albumId, total, total);
            }
            catch { }
            // Set the cover before index_finished so the frontend sees it immediately.
            try { Album.AutoSetCover(albumId); } catch { }
        }

        Log.Info($"[scan] album={albumId} folder='{album.Path}' files={final.Processed} skipped={final.Skipped} merged={mergedCount} failed={final.Failed} time={scanStart.Elapsed.TotalSeconds:F1}s");

        Events.Emit("index_finished", new IndexFinishedPayload
        {
            AlbumId = albumId,
            Phase = final.Phase(),
            Indexed = scanFailed ? previousIndexed : final.Processed,
            Processed = scanFailed ? previousIndexed : final.Processed,
            SearchReady = final.SearchReady,
            Total = scanFailed ? previousTotal : final.Total,
            SearchTotal = final.SearchTotal,
            Skipped = final.Skipped,
            SkippedSize = final.SkippedSize,
            Failed = final.Failed,
            FailedSize = final.FailedSize,
            ScanTotal = final.ScanTotal,
            ScanTotalSize = final.ScanTotalSize,
        });
    }

    static long SafeLength(FileInfo fi)
    {
        try { return fi.Length; } catch { return 0; }
    }

    /// <summary>The walk root keeps the album's own spelling of its path; children use full names.</summary>
    static string Depth0Path(this DirectoryInfo dir, string albumPath, int depth) => depth == 0 ? albumPath : dir.FullName;
}
