using System.Net.Http.Headers;
using System.Text;

namespace Photo.Library.Services;

[CamelCase]
public sealed class BatchDeleteFile
{
    public FileId FileId { get; set; }
    public string FilePath { get; set; } = "";
}

[CamelCase]
public sealed class BatchDeleteResult
{
    public List<FileId> DeletedFileIds { get; set; } = [];
    public long FailedCount { get; set; }
    public List<FileId> TrashFailedFileIds { get; set; } = [];
}

[CamelCase]
public sealed class BatchFileMetadataUpdate
{
    public List<FileId> FileIds { get; set; } = [];
    public bool? IsFavorite { get; set; }
    public int? Rating { get; set; }
    public int? CullingFlag { get; set; }
    public int? RotateDelta { get; set; }
    public string? Comment { get; set; }
}

[CamelCase]
public sealed class ImportOrganizeFinished
{
    public ImportOrganizeResult? Result { get; set; }
    public string? Error { get; set; }
}

/// <summary>
/// File-level catalog operations that keep the filesystem and database consistent, including
/// Live Photo / Apple sidecar groups. Shared by every UI host.
/// </summary>
public static class FileOperations
{
    static readonly object ImportLock = new();
    static bool _importRunning, _importCancelled;

    static readonly HttpClient Http = new(new SocketsHttpHandler { AutomaticDecompression = System.Net.DecompressionMethods.All })
    {
        Timeout = TimeSpan.FromMinutes(2),
    };

    static T Wrap<T>(string context, Func<T> f)
    {
        try { return f(); }
        catch (Exception e) { throw new PhotoLibraryException($"{context}: {e.Message}"); }
    }

    public static string? RenameFile(FileId fileId, string filePath, string newName)
    {
        List<AppleSidecar.SidecarRenamePlan> plans;
        try { plans = AppleSidecar.BuildAppleSidecarRenamePlan(fileId, filePath, newName); }
        catch { return null; }
        if (!AppleSidecar.PreflightRenamePlan(filePath, newName, plans)) return null;
        var originals = AppleSidecar.CollectOriginalRenameDbNames(fileId, plans);

        var renamed = new List<(string, string)>();
        foreach (var plan in plans)
        {
            try { File.Move(plan.OldPath, plan.NewPath); }
            catch (Exception e)
            {
                Log.Error($"Failed to rename sidecar '{plan.OldPath}' to '{plan.NewPath}': {e.Message}");
                AppleSidecar.RollbackRenamedSidecars(renamed);
                return null;
            }
            renamed.Add((plan.OldPath, plan.NewPath));
        }

        var newFilePath = Utils.RenameFile(filePath, newName);
        if (newFilePath is null)
        {
            AppleSidecar.RollbackRenamedSidecars(renamed);
            return null;
        }
        var updates = new List<(FileId, string, string?)> { (fileId, newName, Utils.NaturalSortKey(newName.ToLowerInvariant())) };
        foreach (var plan in plans)
            if (plan.FileId is { } id) updates.Add((id, plan.NewName, Utils.NaturalSortKey(plan.NewName.ToLowerInvariant())));
        try { AFile.BatchUpdateNames(updates); }
        catch (Exception e)
        {
            Log.Error($"Error while renaming file group in DB: {e.Message}");
            AppleSidecar.RollbackRenameChanges(filePath, newFilePath, renamed, originals);
            return null;
        }
        return newFilePath;
    }

    public static string MoveFile(FileId fileId, string filePath, FolderId newFolderId, string newFolderPath, string conflictPolicy)
    {
        AFile? oldInfo = null;
        try { oldInfo = AFile.GetFileInfo(fileId); } catch { }
        AlbumId? oldAlbumId = oldInfo?.AlbumId;
        AlbumId? newAlbumId = null;
        try { newAlbumId = AFolder.GetById(newFolderId)?.AlbumId; } catch { }
        var policy = Utils.ParsePolicy(conflictPolicy);
        var (primaryTarget, plans) = AppleSidecar.ResolveGroupPrimaryTarget(fileId, filePath, newFolderPath, policy);
        var replaced = new List<FileId>();
        var sourceIds = new HashSet<FileId> { fileId };
        foreach (var plan in plans) if (plan.FileId is { } cid) sourceIds.Add(cid);
        if (policy == FileConflictPolicy.Replace)
            AppleSidecar.CollectReplacedFileIdsForTargets(newFolderId, plans.Select(p => p.NewPath).Prepend(primaryTarget), sourceIds, replaced);

        var componentTransfers = new List<(FileId? Id, string Original, TransferResult Transfer)>();
        void RollbackComponents()
        {
            foreach (var (_, original, t) in componentTransfers)
            {
                try { t.RollbackMove(original); } catch { }
            }
        }
        foreach (var plan in plans)
        {
            try { componentTransfers.Add((plan.FileId, plan.OldPath, Utils.MoveFileToPathWithPolicy(plan.OldPath, plan.NewPath, policy))); }
            catch
            {
                RollbackComponents();
                throw;
            }
        }
        TransferResult transfer;
        try { transfer = Utils.MoveFileToPathWithPolicy(filePath, primaryTarget, policy); }
        catch
        {
            RollbackComponents();
            throw;
        }

        var componentIds = componentTransfers.Where(c => c.Id is not null).Select(c => c.Id!.Value).ToList();
        try { AFile.UpdateMovedFileGroup(fileId, componentIds, replaced, newFolderId); }
        catch (Exception error)
        {
            string? rollbackError = null;
            try { transfer.RollbackMove(filePath); } catch (Exception e) { rollbackError = e.Message; }
            RollbackComponents();
            throw new PhotoLibraryException(rollbackError is null
                ? $"Error while moving file group in DB: {error.Message}"
                : $"Error while moving file group in DB: {error.Message}; rollback also failed: {rollbackError}");
        }

        if (oldAlbumId is { } oa && newAlbumId is { } na)
        {
            try { AThumb.RelocateForFile(fileId, oa, na); } catch { }
        }
        foreach (var (componentId, _, t) in componentTransfers)
        {
            if (componentId is { } cid && oldAlbumId is { } o && newAlbumId is { } n)
            {
                try { AThumb.RelocateForFile(cid, o, n); } catch { }
            }
            t.Finalize();
        }
        return transfer.Finalize();
    }

    public static string MoveFileOutsideLibrary(FileId fileId, string filePath, string newFolderPath, string conflictPolicy)
    {
        var policy = Utils.ParsePolicy(conflictPolicy);
        var (primaryTarget, plans) = AppleSidecar.ResolveGroupPrimaryTarget(fileId, filePath, newFolderPath, policy);
        var componentTransfers = new List<(FileId? Id, string Original, TransferResult Transfer)>();
        void RollbackComponents()
        {
            foreach (var (_, original, t) in componentTransfers)
            {
                try { t.RollbackMove(original); } catch { }
            }
        }
        foreach (var plan in plans)
        {
            try { componentTransfers.Add((plan.FileId, plan.OldPath, Utils.MoveFileToPathWithPolicy(plan.OldPath, plan.NewPath, policy))); }
            catch
            {
                RollbackComponents();
                throw;
            }
        }
        TransferResult transfer;
        try { transfer = Utils.MoveFileToPathWithPolicy(filePath, primaryTarget, policy); }
        catch
        {
            RollbackComponents();
            throw;
        }
        var deleteIds = new List<FileId> { fileId };
        deleteIds.AddRange(componentTransfers.Where(c => c.Id is not null).Select(c => c.Id!.Value));
        try { AFile.BatchDelete(deleteIds); }
        catch (Exception error)
        {
            string? rollbackError = null;
            try { transfer.RollbackMove(filePath); } catch (Exception e) { rollbackError = e.Message; }
            RollbackComponents();
            throw new PhotoLibraryException(rollbackError is null
                ? $"Error while removing file from DB: {error.Message}"
                : $"Error while removing file from DB: {error.Message}; rollback also failed: {rollbackError}");
        }
        foreach (var (_, _, t) in componentTransfers) t.Finalize();
        return transfer.Finalize();
    }

    public static string CopyFile(string filePath, string newFolderPath, string conflictPolicy)
    {
        var policy = Utils.ParsePolicy(conflictPolicy);
        var (primaryTarget, plans) = AppleSidecar.ResolveGroupPrimaryTarget(null, filePath, newFolderPath, policy);
        var sidecarTransfers = new List<TransferResult>();
        foreach (var plan in plans)
        {
            try { sidecarTransfers.Add(Utils.CopyFileToPathWithPolicy(plan.OldPath, plan.NewPath, policy)); }
            catch
            {
                AppleSidecar.RollbackCopiedTransfers(sidecarTransfers);
                throw;
            }
        }
        TransferResult transfer;
        try { transfer = Utils.CopyFileToPathWithPolicy(filePath, primaryTarget, policy); }
        catch
        {
            AppleSidecar.RollbackCopiedTransfers(sidecarTransfers);
            throw;
        }
        string copied;
        try { copied = transfer.Finalize(); }
        catch
        {
            AppleSidecar.RollbackCopiedTransfers(sidecarTransfers);
            throw;
        }
        foreach (var t in sidecarTransfers) t.Finalize();
        return copied;
    }

    public static async Task<AFile?> ImportUrl(string url, FolderId folderId, string folderPath)
    {
        HttpResponseMessage response;
        try { response = await Http.GetAsync(url); }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to download image: {e.Message}"); }
        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw new PhotoLibraryException($"Server returned {(int)response.StatusCode} {response.ReasonPhrase}");
            var contentType = response.Content.Headers.ContentType?.ToString()
                              ?? throw new PhotoLibraryException("Response missing Content-Type header");
            var mime = contentType.Split(';')[0].Trim();
            _ = Utils.ImageMimeToExt(mime) ?? throw new PhotoLibraryException($"Unsupported image format: {mime}");
            var originalName = FilenameFromContentDisposition(response.Content.Headers.ContentDisposition)
                               ?? FilenameFromUrl(response.RequestMessage?.RequestUri?.ToString() ?? url)
                               ?? FilenameFromUrl(url);
            byte[] bytes;
            try { bytes = await response.Content.ReadAsByteArrayAsync(); }
            catch (Exception e) { throw new PhotoLibraryException($"Failed to read response: {e.Message}"); }

            return await Task.Run(() =>
            {
                var newPath = (originalName is null ? null : Utils.SaveDownloadedBytesWithName(bytes, mime, originalName, folderPath))
                              ?? Utils.SaveBytesToFolder(bytes, mime, folderPath)
                              ?? throw new PhotoLibraryException("Failed to save downloaded image");
                var fileType = Utils.GetFileType(newPath) ?? throw new PhotoLibraryException($"Unsupported file type: {newPath}");
                return AFile.AddToDb(folderId, newPath, fileType, ScanStamp.Now()).File;
            });
        }
    }

    static string? FilenameFromContentDisposition(ContentDispositionHeaderValue? value)
    {
        if (value is null) return null;
        if (!string.IsNullOrEmpty(value.FileNameStar)) return CleanImportFilename(value.FileNameStar);
        if (!string.IsNullOrEmpty(value.FileName)) return CleanImportFilename(value.FileName.Trim('"'));
        return null;
    }

    static string? FilenameFromUrl(string url)
    {
        var withoutQuery = url.Split('?')[0];
        var withoutFragment = withoutQuery.Split('#')[0];
        var last = withoutFragment.TrimEnd('/').Split('/').LastOrDefault();
        return last is null ? null : CleanImportFilename(PercentDecodeUtf8(last));
    }

    static string? CleanImportFilename(string name)
    {
        var normalized = name.Replace('\\', '/');
        var fileName = normalized.Split('/').Last().Trim();
        return fileName.Length == 0 || fileName.Contains('\0') || fileName is "." or ".." ? null : fileName;
    }

    static string PercentDecodeUtf8(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        var decoded = new List<byte>(bytes.Length);
        for (int i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == '%' && i + 2 < bytes.Length && Convert.FromHexString(Encoding.ASCII.GetString(bytes, i + 1, 2)) is [var b])
            {
                decoded.Add(b);
                i += 2;
                continue;
            }
            decoded.Add(bytes[i]);
        }
        try { return new UTF8Encoding(false, true).GetString(decoded.ToArray()); }
        catch { return value; }
    }

    static AFile ImportClipboardFile(string path, FolderId folderId, string folderPath)
    {
        _ = Utils.GetFileType(path) ?? throw new PhotoLibraryException($"Unsupported file type: {path}");
        var newPath = Utils.ImportFile(path, folderPath) ?? throw new PhotoLibraryException($"Failed to copy file: {path}");
        if (Utils.GetFileType(newPath) is not { } fileType)
        {
            try { File.Delete(newPath); } catch { }
            throw new PhotoLibraryException($"Unsupported file type after copy: {newPath}");
        }
        try { return AFile.AddToDb(folderId, newPath, fileType, ScanStamp.Now()).File; }
        catch
        {
            try { File.Delete(newPath); } catch { }
            throw;
        }
    }

    public static bool HasImportableClipboard()
    {
        try
        {
            if (Clipboard.GetFilePaths().Any(p => File.Exists(p) && Utils.GetFileType(p) is not null)) return true;
            return Clipboard.GetImagePng() is not null;
        }
        catch { return false; }
    }

    /// <summary>
    /// Import copied image files preserving format and metadata; fall back to a PNG only when
    /// the clipboard has pixels without a backing file (a screenshot).
    /// </summary>
    public static List<AFile> ImportClipboard(FolderId folderId, string folderPath)
    {
        var paths = Clipboard.GetFilePaths();
        if (paths.Count > 0)
        {
            var imported = new List<AFile>();
            foreach (var path in paths.Where(File.Exists))
            {
                if (Utils.GetFileType(path) is null) continue;
                try { imported.Add(ImportClipboardFile(path, folderId, folderPath)); }
                catch (Exception e) { Log.Error($"Failed to import clipboard file {path}: {e.Message}"); }
            }
            if (imported.Count > 0) return imported;
            throw new PhotoLibraryException("Clipboard does not contain supported image files");
        }

        var png = Clipboard.GetImagePng() ?? throw new PhotoLibraryException("No image found in clipboard");
        var newPath = Utils.SaveBytesToFolder(png, "image/png", folderPath) ?? throw new PhotoLibraryException("Failed to save clipboard image");
        if (Utils.GetFileType(newPath) is not { } fileType)
        {
            try { File.Delete(newPath); } catch { }
            throw new PhotoLibraryException($"Unsupported file type: {newPath}");
        }
        try { return [AFile.AddToDb(folderId, newPath, fileType, ScanStamp.Now()).File]; }
        catch
        {
            try { File.Delete(newPath); } catch { }
            throw;
        }
    }

    static void DeletePath(string path, bool permanently)
    {
        if (permanently) Utils.DeleteFilePermanently(path);
        else Utils.TrashPath(path);
    }

    public static BatchDeleteResult DeleteFileGroup(FileId fileId, string filePath, bool permanently)
    {
        var components = AFile.LivePhotoComponentFiles(fileId);
        var deleted = new List<FileId>();
        var errors = new List<string>();
        try { DeletePath(filePath, permanently); }
        catch
        {
            if (permanently) throw;
            return new BatchDeleteResult { FailedCount = 1, TrashFailedFileIds = [fileId] };
        }
        deleted.Add(fileId);
        foreach (var component in components)
        {
            if (component.FilePath is not { } path) continue;
            try
            {
                DeletePath(path, permanently);
                if (component.Id is { } id) deleted.Add(id);
            }
            catch (Exception e) { errors.Add($"Failed to delete Live Photo sidecar '{path}': {e.Message}"); }
        }
        try { AppleSidecar.DeleteAppleAaeSidecars(filePath, permanently); }
        catch (Exception e) { errors.Add($"Failed to delete Apple sidecar: {e.Message}"); }

        Wrap("Error while deleting removed files from DB", () => AFile.BatchDelete(deleted));
        foreach (var e in errors) Log.Error(e);
        return new BatchDeleteResult { FailedCount = errors.Count > 0 ? 1 : 0, DeletedFileIds = deleted };
    }

    /// <summary>Delete files together with their Live Photo and Apple sidecar components.</summary>
    public static BatchDeleteResult DeleteFilesGrouped(List<BatchDeleteFile> files, bool permanently)
    {
        var groups = new List<(FileId PrimaryId, string PrimaryPath, List<(FileId, string)> Components, List<string> Aae)>();
        var seenIds = new HashSet<FileId>();
        var seenAae = new HashSet<string>();
        foreach (var file in files)
        {
            if (!seenIds.Add(file.FileId)) continue;
            var components = new List<(FileId, string)>();
            try
            {
                foreach (var c in AFile.LivePhotoComponentFiles(file.FileId))
                    if (c.Id is { } id && c.FilePath is { } p && seenIds.Add(id)) components.Add((id, p));
            }
            catch { }
            var aae = new List<string>();
            foreach (var s in AppleSidecar.AppleAaeSidecarPaths(file.FilePath))
                if (seenAae.Add(Utils.AsciiLower(s))) aae.Add(s);
            groups.Add((file.FileId, file.FilePath, components, aae));
        }

        var result = new BatchDeleteResult();
        foreach (var g in groups)
        {
            try { DeletePath(g.PrimaryPath, permanently); }
            catch
            {
                result.FailedCount++;
                if (!permanently) result.TrashFailedFileIds.Add(g.PrimaryId);
                continue;
            }
            result.DeletedFileIds.Add(g.PrimaryId);
            bool groupFailed = false;
            foreach (var (id, path) in g.Components)
            {
                try
                {
                    DeletePath(path, permanently);
                    result.DeletedFileIds.Add(id);
                }
                catch
                {
                    groupFailed = true;
                    Log.Error($"Failed to delete Live Photo sidecar: {path}");
                }
            }
            foreach (var path in g.Aae)
            {
                try { DeletePath(path, permanently); }
                catch
                {
                    groupFailed = true;
                    Log.Error($"Failed to delete Apple sidecar: {path}");
                }
            }
            if (groupFailed) result.FailedCount++;
        }
        Wrap("Error while deleting files from DB", () => AFile.BatchDelete(result.DeletedFileIds));
        return result;
    }


    /// <summary>
    /// Extract the embedded MP4 of an Android Motion Photo into the cache so it plays through
    /// the normal video pipeline. Cached by size + mtime so edits invalidate it.
    /// </summary>
    public static string PrepareMotionPhotoVideo(FileId fileId)
    {
        var file = Wrap("Error while looking up file", () => AFile.GetFileInfo(fileId)) ?? throw new PhotoLibraryException("File not found in catalog");
        var filePath = string.IsNullOrEmpty(file.FilePath) ? throw new PhotoLibraryException("File has no cataloged path") : file.FilePath;
        long storedOffset = file.MotionPhotoOffset is > 0 ? file.MotionPhotoOffset.Value : throw new PhotoLibraryException("File is not a Motion Photo");

        FileInfo info;
        try
        {
            info = new FileInfo(filePath);
            if (!info.Exists) throw new FileNotFoundException(Utils.NotFoundMessage(filePath));
        }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to stat file: {e.Message}"); }
        long mtime = new DateTimeOffset(info.LastWriteTimeUtc).ToUnixTimeSeconds();
        var cacheDir = Path.Combine(AppConfig.GetAppCacheDir(), AppConfig.Load().CurrentLibraryId, "motion");
        try { Directory.CreateDirectory(cacheDir); }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to create cache dir: {e.Message}"); }

        var prefix = $"{fileId}-{info.Length}-{mtime}-";
        var storedCache = Path.Combine(cacheDir, $"{prefix}{storedOffset}.mp4");
        if (File.Exists(storedCache)) return storedCache;

        // Re-evaluate at playback time so files indexed before a detector improvement use the XMP offset.
        long offset = MotionPhoto.Detect(filePath) ?? storedOffset;
        if (offset >= info.Length || !MotionPhoto.IsMp4AtOffset(filePath, offset))
            throw new PhotoLibraryException("File is not a Motion Photo");
        if (offset != storedOffset)
            Wrap("Failed to update Motion Photo offset", () => AFile.UpdateColumn(fileId, "motion_photo_offset", offset));

        var cachePath = Path.Combine(cacheDir, $"{prefix}{offset}.mp4");
        if (File.Exists(cachePath)) return cachePath;
        ExtractEmbeddedMp4(filePath, offset, cachePath);
        try
        {
            foreach (var f in Directory.EnumerateFiles(cacheDir, $"{fileId}-*.mp4"))
                if (!string.Equals(f, cachePath, StringComparison.Ordinal)) File.Delete(f);
        }
        catch { }
        return cachePath;
    }

    static void ExtractEmbeddedMp4(string source, long offset, string dest)
    {
        var temp = $"{Path.ChangeExtension(dest, null)}.mp4-{Guid.NewGuid()}.part";
        try
        {
            using (var src = File.OpenRead(source))
            using (var dst = File.Create(temp))
            {
                src.Seek(offset, SeekOrigin.Begin);
                src.CopyTo(dst, 1024 * 1024);
                dst.Flush(true);
            }
            try { File.Move(temp, dest); }
            catch when (File.Exists(dest)) { File.Delete(temp); }
        }
        catch (Exception e)
        {
            try { File.Delete(temp); } catch { }
            throw new PhotoLibraryException($"Failed to write cache file: {e.Message}");
        }
    }

    // ------------------------------------------------------------------------------------
    // Imports
    // ------------------------------------------------------------------------------------

    /// <summary>Copy an external media file into a library folder and index it.</summary>
    public static AFile ImportFile(string filePath, FolderId folderId, string folderPath)
    {
        _ = Utils.GetFileType(filePath) ?? throw new PhotoLibraryException($"Unsupported file type: {filePath}");
        var newPath = Utils.ImportFile(filePath, folderPath) ?? throw new PhotoLibraryException($"Failed to copy file: {filePath}");
        if (Utils.GetFileType(newPath) is not { } fileType)
        {
            try { File.Delete(newPath); } catch { }
            throw new PhotoLibraryException($"Unsupported file type after copy: {newPath}");
        }
        return AFile.AddToDb(folderId, newPath, fileType, ScanStamp.Now()).File;
    }

    /// <summary>Save dropped bytes under <paramref name="name"/> in a library folder and index them.</summary>
    public static AFile ImportFileBytes(byte[] bytes, string name, FolderId folderId, string folderPath)
    {
        if (bytes.Length == 0) throw new PhotoLibraryException("Dropped file is empty");
        var newPath = Utils.SaveBytesWithName(bytes, name, folderPath) ?? throw new PhotoLibraryException("Failed to save dropped file");
        if (Utils.GetFileType(newPath) is not { } fileType)
        {
            try { File.Delete(newPath); } catch { }
            throw new PhotoLibraryException($"Unsupported file type: {newPath}");
        }
        return AFile.AddToDb(folderId, newPath, fileType, ScanStamp.Now()).File;
    }

    /// <summary>Index a file that already lives inside a library folder.</summary>
    public static AFile AddFileToDb(FolderId folderId, string filePath)
    {
        var fileType = Utils.GetFileType(filePath) ?? throw new PhotoLibraryException($"Unsupported file type: {filePath}");
        return AFile.AddToDb(folderId, filePath, fileType, ScanStamp.Now()).File;
    }

    public static bool IsImportAndOrganizeRunning
    {
        get { lock (ImportLock) return _importRunning; }
    }

    /// <summary>
    /// Start copying <paramref name="sourcePath"/> into <paramref name="destinationPath"/> organized by
    /// <paramref name="layout"/> on a background thread. Emits import-organize-progress / -finished.
    /// </summary>
    public static void StartImportAndOrganize(AlbumId albumId, string sourcePath, string destinationPath, string layout,
        IEnumerable<string> completedPaths)
    {
        var completed = completedPaths.ToHashSet();
        lock (ImportLock)
        {
            if (_importRunning) throw new PhotoLibraryException("An import is already in progress");
            _importCancelled = false;
            _importRunning = true;
        }
        _ = Task.Run(() =>
        {
            ImportOrganizeFinished payload;
            try
            {
                var result = Utils.ImportAndOrganize(albumId, sourcePath, destinationPath, layout, completed,
                    progress => Events.Emit("import-organize-progress", progress),
                    () => { lock (ImportLock) return _importCancelled; });
                payload = new ImportOrganizeFinished { Result = result };
            }
            catch (Exception e) { payload = new ImportOrganizeFinished { Error = e.Message }; }
            lock (ImportLock) _importRunning = false;
            Events.Emit("import-organize-finished", payload);
        });
    }

    public static void CancelImportAndOrganize()
    {
        lock (ImportLock) _importCancelled = true;
    }

    // ------------------------------------------------------------------------------------
    // Folders
    // ------------------------------------------------------------------------------------

    /// <summary>Find a sibling directory that now carries the folder's recorded filesystem id.</summary>
    static string? FindRenamedSiblingFolder(AlbumId albumId, string folderPath)
    {
        if (AFolder.GetInode(albumId, folderPath) is not { } inode || inode == 0) return null;
        if (PathUtil.Parent(folderPath) is not { } parent) return null;
        try
        {
            foreach (var dir in new DirectoryInfo(parent).EnumerateDirectories())
            {
                if (Utils.IsHidden(dir)) continue;
                try
                {
                    if (FileInfoData.Create(dir.FullName).Inode == inode) return dir.FullName;
                }
                catch { }
            }
        }
        catch { }
        return null;
    }

    /// <summary>Resolve (and register) the catalog folder for a path, following renames by inode.</summary>
    public static AFolder SelectFolder(AlbumId albumId, string folderPath)
    {
        if (!Utils.DirectoryAccessible(folderPath))
        {
            if (FindRenamedSiblingFolder(albumId, folderPath) is { } renamed)
            {
                long? inode = null;
                try { inode = FileInfoData.Create(renamed).Inode is var i && i != 0 ? i : null; } catch { }
                AFolder.MigratePathByInode(albumId, renamed, inode);
                return AFolder.Fetch(renamed) ?? throw new PhotoLibraryException($"Renamed folder missing from DB: {renamed}");
            }
            if (AFolder.Fetch(folderPath) is { } existing && existing.AlbumId == albumId) return existing;
        }
        return Wrap("Error while adding folder to DB", () => AFolder.AddToDb(albumId, folderPath));
    }

    public static string? RenameFolder(string folderPath, string newFolderName)
    {
        var newPath = Utils.RenameFolder(folderPath, newFolderName);
        if (newPath is null) return null;
        try { Album.RenameRootFolder(folderPath, newPath); }
        catch (Exception e)
        {
            Log.Error($"Error while renaming root folder in DB: {e.Message}");
            return null;
        }
        return newPath;
    }

    public static string MoveFolder(string folderPath, AlbumId newAlbumId, string newFolderPath, string policyName)
    {
        AlbumId? oldAlbumId = AFolder.Fetch(folderPath)?.AlbumId;
        var movedKeys = oldAlbumId is { } oa && oa != newAlbumId ? AThumb.GetThumbKeysInSubtree(folderPath) : [];
        var transfer = Utils.MoveFolderWithPolicy(folderPath, newFolderPath, Utils.ParsePolicy(policyName));
        try
        {
            if (policyName == "replace") AFolder.ReplaceMovedFolder(folderPath, newAlbumId, transfer.Path);
            else AFolder.MoveFolder(folderPath, newAlbumId, transfer.Path);
        }
        catch (Exception error)
        {
            string? rollbackError = null;
            try { transfer.RollbackMove(folderPath); } catch (Exception e) { rollbackError = e.Message; }
            throw new PhotoLibraryException(rollbackError is null
                ? $"Error while moving folder in DB: {error.Message}"
                : $"Error while moving folder in DB: {error.Message}; rollback also failed: {rollbackError}");
        }
        if (oldAlbumId is { } old) AThumb.RelocateForThumbKeys(movedKeys, old, newAlbumId);
        return transfer.Finalize();
    }

    public static string MoveFolderOutsideLibrary(string folderPath, string newFolderPath, string policyName)
    {
        var transfer = Utils.MoveFolderWithPolicy(folderPath, newFolderPath, Utils.ParsePolicy(policyName));
        try { AFolder.DeleteFolder(folderPath); }
        catch (Exception error)
        {
            string? rollbackError = null;
            try { transfer.RollbackMove(folderPath); } catch (Exception e) { rollbackError = e.Message; }
            throw new PhotoLibraryException(rollbackError is null
                ? $"Error while removing folder from DB: {error.Message}"
                : $"Error while removing folder from DB: {error.Message}; rollback also failed: {rollbackError}");
        }
        return transfer.Finalize();
    }

    public static string CopyFolder(string folderPath, string newFolderPath, AlbumId? newAlbumId, string policyName)
    {
        var transfer = Utils.CopyFolderWithPolicy(folderPath, newFolderPath, Utils.ParsePolicy(policyName));
        if (newAlbumId is { } albumId)
        {
            try
            {
                if (policyName == "replace") AFolder.ReplaceCopiedFolder(albumId, transfer.Path);
                else AFolder.AddToDb(albumId, transfer.Path);
            }
            catch (Exception error)
            {
                string? rollbackError = null;
                try { transfer.RollbackCopy(); } catch (Exception e) { rollbackError = e.Message; }
                throw new PhotoLibraryException(rollbackError is null
                    ? $"Error while adding copied folder to DB: {error.Message}"
                    : $"Error while adding copied folder to DB: {error.Message}; rollback also failed: {rollbackError}");
            }
        }
        return transfer.Finalize();
    }

    /// <summary>Move a folder to the trash and drop it from the catalog. Returns 0 when trashing failed.</summary>
    public static int DeleteFolder(string folderPath)
    {
        try { Utils.TrashPath(folderPath); }
        catch { return 0; }
        return Wrap("Error while deleting folder from DB", () => AFolder.DeleteFolder(folderPath));
    }

    public static int DeleteFolderPermanently(string folderPath)
    {
        Utils.DeleteFolderPermanently(folderPath);
        return Wrap("Error while deleting folder from DB", () => AFolder.DeleteFolder(folderPath));
    }

    /// <summary>Mark a folder as excluded from (or included in) library-wide browsing and search.</summary>
    public static int SetFolderSearchExcluded(AlbumId albumId, string folderPath, bool isExcluded)
    {
        var folder = Wrap("Error while ensuring folder in DB", () => AFolder.AddToDb(albumId, folderPath));
        var folderId = folder.Id ?? throw new PhotoLibraryException("Folder was saved without an id");
        return Wrap("Error while setting folder search exclusion",
            () => AFolder.UpdateColumn(folderId, "is_excluded_from_search", isExcluded));
    }

    public static async Task SetDesktopWallpaper(string filePath, string? companionPath)
    {
        var source = !string.IsNullOrWhiteSpace(companionPath) && File.Exists(companionPath) ? companionPath : filePath;
        if (!File.Exists(source)) throw new PhotoLibraryException("Wallpaper source file does not exist");
        await Platform.SetDesktopWallpaper(source);
    }
}


