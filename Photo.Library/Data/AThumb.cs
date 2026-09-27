using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using Photo.Library.Core;
using Photo.Library.Host;
using Photo.Library.Services;

namespace Photo.Library.Data;

public sealed class AThumb
{
    public long? Id { get; set; }
    public FileId FileId { get; set; }
    /// <summary>0: success, 1: error, 2: use original.</summary>
    public long ErrorCode { get; set; }

    [JsonIgnore] public byte[]? ThumbData { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ThumbKey { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? ThumbMtime { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public long? ThumbSize { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? UpdatedAt { get; set; }


    static readonly string[] CacheExtensions = ["png", "jpg"];
    // Cache files are written before their database row is updated. Keep recent unreferenced
    // files so maintenance cannot race thumbnail generation.
    static readonly TimeSpan CleanupMinFileAge = TimeSpan.FromMinutes(5);
    const int MaxBackgroundThumbGenerations = 4;

    static readonly object GenerationLock = new();
    static readonly HashSet<string> ActiveGenerations = [];
    static readonly HashSet<string> BackgroundTasks = [];
    static readonly SemaphoreSlim BackgroundPermits = new(MaxBackgroundThumbGenerations);

    public static bool HasActiveBackgroundTasks()
    {
        lock (BackgroundTasks) return BackgroundTasks.Count > 0;
    }

    static bool IsPngBytes(byte[] d) => d.Length >= 4 && d[0] == 0x89 && d[1] == 0x50 && d[2] == 0x4E && d[3] == 0x47;

    static bool IsCompleteJpeg(byte[] d) =>
        d.Length >= 5 && d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF && d[^2] == 0xFF && d[^1] == 0xD9;

    /// <summary>
    /// A file has one active thumbnail record. Serializing every size for a file prevents an
    /// older in-flight request from overwriting a newer thumbnail-size selection.
    /// </summary>
    static string GenerationLockKey(FileId fileId) => fileId.ToString();

    sealed class GenerationGuard(string key) : IDisposable
    {
        public void Dispose()
        {
            lock (GenerationLock)
            {
                ActiveGenerations.Remove(key);
                Monitor.PulseAll(GenerationLock);
            }
        }
    }

    static GenerationGuard AcquireGenerationGuard(FileId fileId)
    {
        var key = GenerationLockKey(fileId);
        lock (GenerationLock)
        {
            while (ActiveGenerations.Contains(key)) Monitor.Wait(GenerationLock);
            ActiveGenerations.Add(key);
        }
        return new GenerationGuard(key);
    }

    static bool TryBeginBackgroundTask(FileId fileId)
    {
        lock (BackgroundTasks) return BackgroundTasks.Add(GenerationLockKey(fileId));
    }

    static void FinishBackgroundTask(FileId fileId)
    {
        lock (BackgroundTasks) BackgroundTasks.Remove(GenerationLockKey(fileId));
    }

    static DateTimeOffset? GetSourceMtime(string filePath)
    {
        try
        {
            if (!File.Exists(filePath)) return null;
            return DateTimeOffset.FromUnixTimeSeconds(new DateTimeOffset(File.GetLastWriteTimeUtc(filePath)).ToUnixTimeSeconds());
        }
        catch { return null; }
    }

    static string GetCurrentLibraryId()
    {
        try { return AppConfig.Load().CurrentLibraryId; } catch { return "default"; }
    }

    static string BuildThumbKey(string libraryId, FileId fileId, int thumbnailSize, DateTimeOffset? sourceMtime, int orientation,
        bool? rawThumbnailSource)
    {
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hasher.AppendData("lap-thumb-v1"u8);
        hasher.AppendData(Encoding.UTF8.GetBytes(libraryId));
        // Hashed as the raw row id: existing cache keys depend on this exact encoding.
        hasher.AppendData(BitConverter.GetBytes(fileId.Value));
        hasher.AppendData(BitConverter.GetBytes((uint)thumbnailSize));
        hasher.AppendData(BitConverter.GetBytes(orientation));
        // Hashed as Unix seconds: existing cache keys depend on this exact encoding.
        hasher.AppendData(BitConverter.GetBytes(sourceMtime?.ToUnixTimeSeconds() ?? 0L));
        if (rawThumbnailSource is { } preferEmbedded)
            hasher.AppendData(preferEmbedded ? "raw-embedded"u8 : "raw-rendered"u8);
        var hash = Convert.ToHexStringLower(hasher.GetHashAndReset());
        return rawThumbnailSource switch { true => "e" + hash, false => "r" + hash, null => hash };
    }

    static AlbumId? GetFileAlbumId(FileId fileId) => AFile.GetFileInfo(fileId)?.AlbumId;

    static string GetThumbCachePathForKey(string libraryId, AlbumId albumId, string thumbKey, string extension)
    {
        if (thumbKey.Length < 2) throw new PhotoLibraryException("Invalid thumbnail cache key");
        return Path.Combine(AppConfig.GetAppCacheDir(), libraryId, albumId.ToString(), thumbKey[..2], $"{thumbKey}.{extension}");
    }

    static byte[]? ReadThumbCacheBytes(string libraryId, AlbumId albumId, string thumbKey, string preferredExtension)
    {
        var extensions = preferredExtension == "png" ? CacheExtensions : ["jpg", "png"];
        foreach (var ext in extensions)
        {
            var path = GetThumbCachePathForKey(libraryId, albumId, thumbKey, ext);
            if (!File.Exists(path)) continue;
            var data = File.ReadAllBytes(path);
            if ((ext == "png" && IsPngBytes(data)) || (ext == "jpg" && IsCompleteJpeg(data))) return data;
        }
        return null;
    }

    static string WriteThumbCacheBytes(string libraryId, AlbumId albumId, string thumbKey, byte[] data)
    {
        var ext = IsPngBytes(data) ? "png" : IsCompleteJpeg(data) ? "jpg" : throw new PhotoLibraryException("Invalid thumbnail data");
        var path = GetThumbCachePathForKey(libraryId, albumId, thumbKey, ext);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = $"{path}.{Environment.ProcessId}.{DateTime.UtcNow.Ticks}.tmp";
        File.WriteAllBytes(temp, data);
        try { File.Move(temp, path, overwrite: true); }
        catch
        {
            try { File.Delete(temp); } catch { }
            throw;
        }
        return path;
    }

    static void DeleteThumbCacheForKey(string libraryId, AlbumId albumId, string thumbKey)
    {
        foreach (var ext in CacheExtensions)
        {
            try { File.Delete(GetThumbCachePathForKey(libraryId, albumId, thumbKey, ext)); } catch { }
        }
    }

    [CamelCase]
    public sealed class CleanupResult
    {
        public long FilesRemoved { get; set; }
        public long BytesFreed { get; set; }
    }

    /// <summary>
    /// Remove cache files no longer referenced by the target library's athumbs table.
    /// Falls back to the current library when <paramref name="libraryId"/> is empty.
    /// </summary>
    public static CleanupResult CleanUnusedCache(string? libraryId)
    {
        var target = string.IsNullOrEmpty(libraryId) ? GetCurrentLibraryId() : libraryId;
        HashSet<string> referenced;
        if (target == GetCurrentLibraryId())
        {
            using var conn = Database.Open();
            referenced = conn.Query("SELECT thumb_key FROM athumbs WHERE thumb_key IS NOT NULL", r => r.S(0)).ToHashSet();
        }
        else
        {
            var dbPath = Storage.GetLibraryDbPath(target);
            try
            {
                using var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath }.ToString());
                conn.Open();
                referenced = conn.Query("SELECT thumb_key FROM athumbs WHERE thumb_key IS NOT NULL", r => r.S(0)).ToHashSet();
            }
            catch (Exception e) { throw new PhotoLibraryException($"Failed to open library DB: {e.Message}"); }
        }

        var result = new CleanupResult();
        var root = Path.Combine(AppConfig.GetAppCacheDir(), target);
        if (!Directory.Exists(root)) return result;

        foreach (var file in Directory.EnumerateFiles(root, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
        {
            var ext = Path.GetExtension(file);
            if (ext is not (".jpg" or ".png")) continue;
            var key = Path.GetFileNameWithoutExtension(file);
            if (referenced.Contains(key)) continue;
            try
            {
                var info = new FileInfo(file);
                if (DateTime.UtcNow - info.LastWriteTimeUtc < CleanupMinFileAge) continue;
                long bytes = info.Length;
                info.Delete();
                result.FilesRemoved++;
                result.BytesFreed += bytes;
            }
            catch { }
        }
        return result;
    }

    static void RelocateThumbCacheForKey(string libraryId, string thumbKey, AlbumId oldAlbumId, AlbumId newAlbumId)
    {
        foreach (var ext in CacheExtensions)
        {
            var oldPath = GetThumbCachePathForKey(libraryId, oldAlbumId, thumbKey, ext);
            if (!File.Exists(oldPath)) continue;
            var newPath = GetThumbCachePathForKey(libraryId, newAlbumId, thumbKey, ext);
            Directory.CreateDirectory(Path.GetDirectoryName(newPath)!);
            try { File.Move(oldPath, newPath, overwrite: true); }
            catch
            {
                File.Copy(oldPath, newPath, overwrite: true);
                try { File.Delete(oldPath); } catch { }
            }
        }
    }

    public static List<string> GetThumbKeysInSubtree(string folderPath)
    {
        using var conn = Database.Open();
        return conn.Query("""
            SELECT t.thumb_key FROM athumbs t
             JOIN afiles a ON t.file_id = a.id
             JOIN afolders b ON a.folder_id = b.id
             WHERE t.thumb_key IS NOT NULL AND (b.path = ?1 OR b.path LIKE ?2 ESCAPE '\')
            """, r => r.S(0), folderPath, SqlPatterns.SubtreeLikePattern(folderPath));
    }

    public static void RelocateForThumbKeys(IEnumerable<string> thumbKeys, AlbumId oldAlbumId, AlbumId newAlbumId)
    {
        if (oldAlbumId == newAlbumId) return;
        var libraryId = GetCurrentLibraryId();
        foreach (var key in thumbKeys)
        {
            try { RelocateThumbCacheForKey(libraryId, key, oldAlbumId, newAlbumId); }
            catch (Exception e) { Log.Error($"Error while relocating folder thumbnail cache: {e.Message}"); }
        }
    }

    public static void RelocateForFile(FileId fileId, AlbumId oldAlbumId, AlbumId newAlbumId)
    {
        if (oldAlbumId == newAlbumId) return;
        if (FetchThumbKey(fileId) is not { } key) return;
        RelocateThumbCacheForKey(GetCurrentLibraryId(), key, oldAlbumId, newAlbumId);
    }

    static AThumb NewForLibrary(FileId fileId, string filePath, long fileType, int orientation, int thumbnailSize,
        bool preferEmbeddedRaw, string libraryId, TimeSpan? knownDuration, int? seekPercent)
    {
        byte[]? data = null;
        long errorCode = 1;
        try
        {
            data = fileType switch
            {
                1 => ImageUtil.IsHeicPath(filePath)
                    ? Heif.GetThumbnail(filePath, orientation, thumbnailSize)
                    : ImageUtil.GetImageThumbnail(filePath, orientation, thumbnailSize),
                2 => Video.GetVideoThumbnailSync(filePath, thumbnailSize, knownDuration, seekPercent),
                3 => ImageUtil.GetRawThumbnail(filePath, orientation, thumbnailSize, preferEmbeddedRaw),
                _ => null,
            };
            if (data is not null) errorCode = 0;
        }
        catch { data = null; }

        var mtime = GetSourceMtime(filePath);
        return new AThumb
        {
            FileId = fileId,
            ErrorCode = errorCode,
            ThumbData = data,
            ThumbKey = data is null ? null : BuildThumbKey(libraryId, fileId, thumbnailSize, mtime, orientation,
                fileType == 3 ? preferEmbeddedRaw : null),
            ThumbMtime = mtime,
            ThumbSize = thumbnailSize,
            UpdatedAt = Time.Now(),
        };
    }

    int Insert()
    {
        using var conn = Database.Open();
        return conn.Exec("""
            INSERT OR REPLACE INTO athumbs (file_id, error_code, thumb_data, thumb_key, thumb_mtime, thumb_size, updated_at)
            VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7)
            """, FileId, ErrorCode, ThumbData, ThumbKey, ThumbMtime, ThumbSize, UpdatedAt);
    }

    static AThumb HydrateOutputBytesForLibrary(AThumb thumb, string libraryId)
    {
        if (thumb.ThumbData is null && thumb.ThumbKey is { } key && AFile.GetFileInfo(thumb.FileId) is { AlbumId: { } albumId } file)
        {
            var ext = file.FilePath is { } p && ImageUtil.ShouldUsePngThumbnail(p) ? "png" : "jpg";
            thumb.ThumbData = ReadThumbCacheBytes(libraryId, albumId, key, ext);
        }
        return thumb;
    }

    static AThumb FromRow(SqliteDataReader r) => new()
    {
        Id = r.L(0),
        FileId = r.Id<FileId>(1),
        ErrorCode = r.L(2),
        ThumbData = r.Blob(3),
        ThumbKey = r.SN(4),
        ThumbMtime = r.TimeN(5),
        ThumbSize = r.LN(6),
        UpdatedAt = r.TimeN(7),
    };

    const string SelectColumns = "SELECT id, file_id, error_code, thumb_data, thumb_key, thumb_mtime, thumb_size, updated_at FROM athumbs";

    public static AThumb? Fetch(FileId fileId) => FetchForLibrary(fileId, GetCurrentLibraryId());

    public static AThumb? FetchForLibrary(FileId fileId, string libraryId)
    {
        AThumb? thumb;
        using (var conn = Database.Open())
            thumb = conn.QueryRowOpt($"{SelectColumns} WHERE file_id = ?1", FromRow, fileId);
        return thumb is null ? null : HydrateOutputBytesForLibrary(thumb, libraryId);
    }

    public static Dictionary<FileId, AThumb> FetchMany(IReadOnlyList<FileId> fileIds) =>
        FetchManyForLibrary(fileIds, GetCurrentLibraryId());

    public static Dictionary<FileId, AThumb> FetchManyForLibrary(IReadOnlyList<FileId> fileIds, string libraryId)
    {
        var result = new Dictionary<FileId, AThumb>(fileIds.Count);
        if (fileIds.Count == 0) return result;
        List<AThumb> rows = [];
        using (var conn = Database.Open())
        {
            foreach (var chunk in fileIds.Chunk(900))
                rows.AddRange(conn.Query($"{SelectColumns} WHERE file_id IN ({Sql.Placeholders(chunk.Length)})", FromRow,
                    chunk.Cast<object?>().ToArray()));
        }
        foreach (var row in rows)
        {
            var thumb = HydrateOutputBytesForLibrary(row, libraryId);
            result[thumb.FileId] = thumb;
        }
        return result;
    }

    /// <summary>
    /// A quality setting change must not invalidate the existing cache while browsing.
    /// Explicit refresh actions regenerate at the requested size.
    /// </summary>
    bool IsStale(string filePath)
    {
        var current = GetSourceMtime(filePath);
        return (ThumbMtime, current) switch
        {
            ({ } cached, { } source) => cached != source,
            (null, not null) => true,
            // The album root may have been temporarily renamed outside Photo.Library.
            (_, null) => false,
        };
    }

    /// <summary>
    /// Whether an explicit album re-scan should regenerate this thumbnail at the currently
    /// selected size and RAW thumbnail source.
    /// </summary>
    public static bool NeedsThumbnailRegeneration(FileId fileId, int thumbnailSize, bool preferEmbeddedRaw)
    {
        AThumb? thumbnail;
        try { thumbnail = Fetch(fileId); } catch { return false; }
        if (thumbnail is null || thumbnail.ErrorCode == 2) return false;
        bool sizeChanged = thumbnail.ThumbSize != thumbnailSize;
        AFile? file;
        try { file = AFile.GetFileInfo(fileId); } catch { return sizeChanged; }
        if (file is null || (file.FileType ?? 0) != 3) return sizeChanged;
        if (sizeChanged) return true;
        var expected = BuildThumbKey(GetCurrentLibraryId(), fileId, thumbnailSize,
            file.FilePath is { } p ? GetSourceMtime(p) : null, (int)(file.EOrientation ?? 1), preferEmbeddedRaw);
        return thumbnail.ThumbKey != expected;
    }

    static string? FetchThumbKey(FileId fileId)
    {
        using var conn = Database.Open();
        return conn.QueryRowOpt("SELECT thumb_key FROM athumbs WHERE file_id = ?1", r => r.SN(0), fileId);
    }

    static AThumb PersistCacheAndClearBlob(AThumb thumbnail, string filePath, int thumbnailSize, int orientation)
    {
        if (thumbnail.ThumbData is not { } data) return HydrateOutputBytesForLibrary(thumbnail, GetCurrentLibraryId());

        var libraryId = GetCurrentLibraryId();
        var mtime = GetSourceMtime(filePath);
        var now = Time.Now();
        var key = thumbnail.ThumbKey ?? BuildThumbKey(libraryId, thumbnail.FileId, thumbnailSize, mtime, orientation, null);
        var albumId = GetFileAlbumId(thumbnail.FileId)
            ?? throw new PhotoLibraryException($"Album not found for thumbnail file: {thumbnail.FileId}");
        WriteThumbCacheBytes(libraryId, albumId, key, data);

        using (var conn = Database.Open())
            conn.Exec("""
                UPDATE athumbs
                SET thumb_key = ?2, thumb_mtime = ?3, thumb_size = ?4, updated_at = ?5, thumb_data = NULL
                WHERE file_id = ?1
                """, thumbnail.FileId, key, mtime, thumbnailSize, now);

        thumbnail.ThumbKey = key;
        thumbnail.ThumbMtime = mtime;
        thumbnail.ThumbSize = thumbnailSize;
        thumbnail.UpdatedAt = now;
        return HydrateOutputBytesForLibrary(thumbnail, libraryId);
    }

    static AThumb EnsureCached(AThumb thumbnail, string filePath, int thumbnailSize, int orientation)
    {
        if (thumbnail.ErrorCode != 0) return thumbnail;
        if (thumbnail.ThumbData is not null) return PersistCacheAndClearBlob(thumbnail, filePath, thumbnailSize, orientation);
        if (thumbnail.ThumbKey is not null) return HydrateOutputBytesForLibrary(thumbnail, GetCurrentLibraryId());
        return thumbnail;
    }

    static AThumb? CreateCacheBackedThumbForLibrary(FileId fileId, string filePath, long fileType, int orientation,
        int thumbnailSize, bool preferEmbeddedRaw, string libraryId, TimeSpan? knownDuration, int? seekPercent)
    {
        AThumb thumb;
        try
        {
            thumb = NewForLibrary(fileId, filePath, fileType, orientation, thumbnailSize, preferEmbeddedRaw, libraryId,
                knownDuration, seekPercent);
        }
        catch
        {
            thumb = new AThumb
            {
                FileId = fileId,
                ErrorCode = 1,
                ThumbMtime = GetSourceMtime(filePath),
                ThumbSize = thumbnailSize,
                UpdatedAt = Time.Now(),
            };
        }

        if (thumb.ErrorCode == 0 && thumb.ThumbData is { } data && thumb.ThumbKey is { } key)
        {
            var albumId = GetFileAlbumId(fileId) ?? throw new PhotoLibraryException($"Album not found for thumbnail file: {fileId}");
            WriteThumbCacheBytes(libraryId, albumId, key, data);
            thumb.ThumbData = null;
        }

        thumb.Insert();
        return FetchForLibrary(fileId, libraryId);
    }

    static AThumb? CreateCacheBackedThumb(FileId fileId, string filePath, long fileType, int orientation, int thumbnailSize,
        bool preferEmbeddedRaw, TimeSpan? knownDuration, int? seekPercent) =>
        CreateCacheBackedThumbForLibrary(fileId, filePath, fileType, orientation, thumbnailSize, preferEmbeddedRaw,
            GetCurrentLibraryId(), knownDuration, seekPercent);

    public static AThumb? GetThumbIfAvailable(FileId fileId, string filePath, int thumbnailSize, int orientation,
        bool preferEmbeddedRaw, bool forceRegenerate)
    {
        if (forceRegenerate)
        {
            try { Delete(fileId); } catch { }
            return null;
        }

        AThumb? thumbnail = null;
        try { thumbnail = Fetch(fileId); } catch { }
        if (thumbnail is null) return null;

        if (thumbnail.ErrorCode == 1)
        {
            if (thumbnail.IsStale(filePath))
            {
                try { Delete(fileId); } catch { }
                return null;
            }
            return thumbnail;
        }
        // `error_code = 2` was a legacy shortcut that asked the webview to load
        // the source file directly.  It is not a displayable thumbnail, so
        // discard it and let the caller regenerate a cache-backed preview.
        if (thumbnail.ErrorCode == 2)
        {
            try { Delete(fileId); } catch { }
            return null;
        }
        if (thumbnail.IsStale(filePath))
        {
            try { Delete(fileId); } catch { }
            return null;
        }

        var hydrated = EnsureCached(thumbnail, filePath, thumbnailSize, orientation);
        if (hydrated.ThumbData is not null) return hydrated;
        try { Delete(fileId); } catch { }
        return null;
    }

    public static AThumb? ResolveFetchedThumbIfAvailable(AThumb thumbnail, string filePath, int thumbnailSize,
        int orientation, bool preferEmbeddedRaw, bool forceRegenerate, bool trustCached)
    {
        if (forceRegenerate)
        {
            try { Delete(thumbnail.FileId); } catch { }
            return null;
        }
        if (thumbnail.ErrorCode == 1)
        {
            if (thumbnail.IsStale(filePath))
            {
                try { Delete(thumbnail.FileId); } catch { }
                return null;
            }
            return thumbnail;
        }
        if (thumbnail.ErrorCode == 2)
        {
            try { Delete(thumbnail.FileId); } catch { }
            return null;
        }
        if (!trustCached && thumbnail.IsStale(filePath))
        {
            try { Delete(thumbnail.FileId); } catch { }
            return null;
        }
        var hydrated = EnsureCached(thumbnail, filePath, thumbnailSize, orientation);
        if (hydrated.ThumbData is not null) return hydrated;
        try { Delete(hydrated.FileId); } catch { }
        return null;
    }

    public static void ScheduleBackgroundGenerationForLibrary(FileId fileId, string filePath, long fileType, int orientation,
        int thumbnailSize, bool preferEmbeddedRaw, AlbumId? albumId, bool forceRegenerate, int? seekPercent)
    {
        if (!TryBeginBackgroundTask(fileId)) return;

        _ = Task.Run(async () =>
        {
            try
            {
                await BackgroundPermits.WaitAsync();
                try
                {
                    TimeSpan? duration = null;
                    if (fileType == 2)
                    {
                        try { duration = AFile.GetFileInfo(fileId)?.Duration; } catch { }
                    }
                    AThumb? generated = null;
                    try
                    {
                        generated = GetOrCreateThumb(fileId, filePath, fileType, orientation, thumbnailSize, preferEmbeddedRaw,
                            forceRegenerate, duration, seekPercent);
                    }
                    catch { }

                    if (generated is not null && albumId is not null)
                    {
                        Events.Emit("thumbnail_ready", new Dictionary<string, object?>
                        {
                            ["album_id"] = albumId,
                            ["file_ids"] = new[] { fileId },
                            ["invalidate"] = forceRegenerate,
                        });
                    }
                }
                finally { BackgroundPermits.Release(); }
            }
            finally { FinishBackgroundTask(fileId); }
        });
    }

    public static AThumb? GetOrCreateThumb(FileId fileId, string filePath, long fileType, int orientation, int thumbnailSize,
        bool preferEmbeddedRaw, bool forceRegenerate, TimeSpan? knownDuration, int? seekPercent)
    {
        if (forceRegenerate)
        {
            try { Delete(fileId); } catch { }
        }
        else if (GetThumbIfAvailable(fileId, filePath, thumbnailSize, orientation, preferEmbeddedRaw, false) is { } thumb
                 && thumb.ErrorCode != 1)
        {
            return thumb;
        }

        using var guard = AcquireGenerationGuard(fileId);

        if (!forceRegenerate
            && GetThumbIfAvailable(fileId, filePath, thumbnailSize, orientation, preferEmbeddedRaw, false) is { } hydrated
            && hydrated.ErrorCode != 1)
        {
            return hydrated;
        }

        return CreateCacheBackedThumb(fileId, filePath, fileType, orientation, thumbnailSize, preferEmbeddedRaw,
            knownDuration, seekPercent);
    }

    public static int Delete(FileId fileId)
    {
        try
        {
            if (FetchThumbKey(fileId) is { } key && AFile.GetFileInfo(fileId) is { AlbumId: { } albumId })
                DeleteThumbCacheForKey(GetCurrentLibraryId(), albumId, key);
        }
        catch { }
        using var conn = Database.Open();
        return conn.Exec("DELETE FROM athumbs WHERE file_id = ?1", fileId);
    }

    /// <summary>Thumbnail count of a folder.</summary>
    public static long GetFolderThumbCount(long fileType, FolderId folderId)
    {
        var conditions = new List<string> { "a.folder_id = ?" };
        if (AFile.FileTypeCondition(fileType) is { } ft) conditions.Add(ft);
        var query = "SELECT COUNT(b.id) FROM afiles a JOIN athumbs b ON a.id = b.file_id WHERE " + string.Join(" AND ", conditions);
        using var conn = Database.Open();
        return conn.QueryLong(query, folderId);
    }
}
