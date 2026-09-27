using System.Collections.Concurrent;

namespace Photo.Library.Services;

[CamelCase]
public sealed class ExtensionOption
{
    public string Value { get; set; } = "";
    public string Label { get; set; } = "";
}

[CamelCase]
public sealed class SupportedFormatExtensions
{
    public List<string> Image { get; set; } = [];
    public List<string> Raw { get; set; } = [];
    public List<string> Video { get; set; } = [];
    public List<ExtensionOption> Options { get; set; } = [];
}

[CamelCase]
public sealed class CollectionAddResult
{
    public int Added { get; set; }
    public int Skipped { get; set; }
    public List<FileId> AddedFileIds { get; set; } = [];
    public List<FileId> SkippedFileIds { get; set; } = [];
}

/// <summary>
/// Library- and album-level workflows (switching libraries, album lifecycle, indexing, database
/// storage) with the ordering and locking rules every UI host must follow.
/// </summary>
public static class LibraryOperations
{
    /// <summary>Per-album indexing cancellation flags.</summary>
    public static readonly ConcurrentDictionary<AlbumId, bool> IndexCancellation = new();

    static T Wrap<T>(string context, Func<T> f)
    {
        try { return f(); }
        catch (Exception e) { throw new PhotoLibraryException($"{context}: {e.Message}"); }
    }

    // Ordered like the original NORMAL_IMGS / FFMPEG_BACKED_IMGS / RAW_IMGS / VIDEOS constants.
    public static readonly string[] NormalImgsOrdered =
        ["jpg", "jpeg", "jfif", "png", "gif", "bmp", "tif", "tiff", "webp", "avif", "heic", "heif", "hif", "jxl"];
    public static readonly string[] FfmpegBackedOrdered =
        ["psd", "exr", "hdr", "rgbe", "tga", "dds", "qoi", "jp2", "j2k", "j2c", "jpc", "jpf", "jpx", "dpx"];
    public static readonly string[] RawOrdered =
    [
        "cr2", "cr3", "crw", "nef", "nrw", "arw", "srf", "sr2", "raf", "rw2", "orf", "pef", "dng", "srw", "rwl",
        "mrw", "3fr", "mos", "iiq", "dcr", "kdc", "erf", "mef", "raw", "mdc",
    ];
    public static readonly string[] VideosOrdered =
        ["mpg", "mpeg", "mp4", "mkv", "avi", "mov", "webm", "flv", "wmv", "3gp", "m4v", "hevc", "asf", "mts", "m2ts", "mod", "tod", "ts"];

    public static string ExtensionDescription(string ext) => ext switch
    {
        "3fr" => "Hasselblad RAW",
        "3gp" => "3GPP Multimedia",
        "arw" => "Sony Alpha RAW",
        "asf" => "Advanced Systems Format",
        "avi" => "Audio Video Interleave",
        "avif" => "AV1 Image File Format",
        "bmp" => "Bitmap Image File",
        "cr2" => "Canon RAW 2",
        "cr3" => "Canon RAW 3",
        "crw" => "Canon RAW",
        "dcr" => "Kodak RAW",
        "dds" => "DirectDraw Surface",
        "dng" => "Digital Negative",
        "dpx" => "Digital Picture Exchange",
        "erf" => "Epson RAW",
        "exr" => "OpenEXR High Dynamic Range Image",
        "flv" => "Flash Video",
        "gif" => "Graphics Interchange Format",
        "hdr" => "Radiance High Dynamic Range Image",
        "heic" => "High Efficiency Image Container",
        "heif" => "High Efficiency Image File",
        "hevc" => "High Efficiency Video Coding",
        "hif" => "HEIF Image File",
        "j2c" => "JPEG 2000 Codestream",
        "j2k" => "JPEG 2000 Codestream",
        "jp2" => "JPEG 2000 Image",
        "jpc" => "JPEG 2000 Codestream",
        "jpeg" => "Joint Photographic Experts Group",
        "jfif" => "JPEG File Interchange Format",
        "jpf" => "JPEG 2000 Image",
        "jpg" => "Joint Photographic Experts Group",
        "jpx" => "JPEG 2000 Extended Image",
        "jxl" => "JPEG XL",
        "kdc" => "Kodak Digital Camera RAW",
        "m2ts" => "Blu-ray BDAV Video",
        "m4v" => "MPEG-4 Video",
        "mdc" => "Minolta RAW",
        "mef" => "Mamiya RAW",
        "mkv" => "Matroska Video",
        "mod" => "Camcorder Video",
        "mos" => "Leaf RAW",
        "mov" => "QuickTime Movie",
        "mp4" => "MPEG-4 Video",
        "mpeg" => "Moving Picture Experts Group Video",
        "mpg" => "MPEG Video",
        "mrw" => "Minolta RAW",
        "mts" => "AVCHD Video",
        "nef" => "Nikon Electronic Format",
        "nrw" => "Nikon RAW",
        "orf" => "Olympus RAW Format",
        "pef" => "Pentax Electronic File",
        "png" => "Portable Network Graphics",
        "psd" => "Photoshop Document",
        "qoi" => "Quite OK Image",
        "raf" => "Fujifilm RAW",
        "raw" => "Generic Camera RAW",
        "rgbe" => "Radiance RGBE Image",
        "rw2" => "Panasonic RAW 2",
        "rwl" => "Leica RAW",
        "sr2" => "Sony RAW 2",
        "srf" => "Sony RAW Format",
        "srw" => "Samsung RAW",
        "tga" => "Truevision Targa Image",
        "tif" => "Tagged Image File",
        "tiff" => "Tagged Image File Format",
        "tod" => "JVC HD Camcorder Video",
        "ts" => "MPEG Transport Stream",
        "webm" => "WebM Video",
        "webp" => "Web Picture Format",
        "wmv" => "Windows Media Video",
        _ => "File Format",
    };

    public static SupportedFormatExtensions GetSupportedFormatExtensions()
    {
        var image = NormalImgsOrdered.Concat(FfmpegBackedOrdered).ToList();
        var raw = RawOrdered.ToList();
        var video = VideosOrdered.ToList();
        var options = image.Concat(raw).Concat(video)
            .Select(ext => new ExtensionOption { Value = ext, Label = $"{ext.ToUpperInvariant()} ({ExtensionDescription(ext)})" })
            .OrderBy(o => o.Value, StringComparer.Ordinal)
            .ToList();
        return new SupportedFormatExtensions { Image = image, Raw = raw, Video = video, Options = options };
    }

    // ------------------------------------------------------------------------------------
    // Libraries and database storage
    // ------------------------------------------------------------------------------------

    /// <summary>
    /// Switch the current library, reopen its database and restart background folder sync.
    /// Returns false when the new library's database is corrupted (the switch still happened).
    /// </summary>
    public static async Task<bool> SwitchLibrary(string id)
    {
        bool corrupted = await Task.Run(() =>
        {
            AppConfig.SwitchLibrary(id);
            Utils.ClearAlbumAccessibility();
            Database.ClearConnPool();
            try
            {
                Database.CreateDb();
                return false;
            }
            catch (PhotoLibraryException e) when (e.Message == Database.DbCorruptedMsg) { return true; }
        });
        if (corrupted) return false;
        await Task.Run(() =>
        {
            try { Utils.RefreshAllAlbumAccessibility(Album.GetAllAlbums()); }
            catch (Exception e) { throw new PhotoLibraryException($"Error while checking albums after switching library: {e.Message}"); }
        });
        Utils.StartFolderMtimeSync();
        return true;
    }

    public static void EnsureDbStorageChangeAllowed()
    {
        if (Storage.IsDbMigrationInProgress) throw new PhotoLibraryException("Database storage migration is already in progress.");
        bool indexing = false;
        try { indexing = AppConfig.GetCurrentLibraryState().Index.Status == 1; } catch { }
        if (indexing) throw new PhotoLibraryException("Cannot change database storage while library indexing is running.");
        if (FaceService.IsIndexing) throw new PhotoLibraryException("Cannot change database storage while face indexing is running.");
        if (AThumb.HasActiveBackgroundTasks())
            throw new PhotoLibraryException("Cannot change database storage while thumbnails are still being generated.");
    }

    /// <summary>The database moved without a library switch: drop pooled connections and re-validate.</summary>
    static void RevalidateDbAfterPathChange()
    {
        Database.ClearConnPool();
        try { Database.CreateDb(); }
        catch (Exception e) { Log.Error($"db storage dir changed: post-move create_db failed: {e.Message}"); }
    }

    public static string ChangeDbStorageDir(string newDir)
    {
        EnsureDbStorageChangeAllowed();
        var result = Storage.ChangeDbStorageDir(newDir);
        RevalidateDbAfterPathChange();
        return result;
    }

    public static string ResetDbStorageDir()
    {
        EnsureDbStorageChangeAllowed();
        var result = Storage.ResetDbStorageDir();
        RevalidateDbAfterPathChange();
        return result;
    }

    // ------------------------------------------------------------------------------------
    // Albums
    // ------------------------------------------------------------------------------------

    public static List<Album> GetAllAlbums(bool refreshAccessibility)
    {
        // Best-effort: repair stale covers so the album list never renders a broken thumbnail.
        var albums = Wrap("Error while getting all albums", Album.GetAllAlbums);
        foreach (var album in albums)
        {
            if (album.Id is { } id)
            {
                try { Album.AutoSetCover(id); } catch { }
            }
        }
        albums = Wrap("Error while getting all albums", Album.GetAllAlbums);
        if (refreshAccessibility) Utils.RefreshAllAlbumAccessibility(albums);
        else foreach (var album in albums) Utils.ApplyAlbumAccessibility(album);
        return albums;
    }

    public static List<AFolder> GetAllAlbumFolders()
    {
        var albums = Album.GetAllAlbums();
        return AFolder.GetAll().Where(f => albums.FirstOrDefault(al => al.Id == f.AlbumId) is { } album
                                           && !album.ExcludesPath(f.Path)).ToList();
    }

    public static Album GetAlbum(AlbumId albumId)
    {
        var album = Wrap("Error while getting one album", () => Album.GetAlbumById(albumId));
        Utils.ApplyAlbumAccessibility(album);
        return album;
    }

    public static bool CheckAlbumAccessibility(AlbumId albumId)
    {
        var album = Wrap("Error while checking album accessibility", () => Album.GetAlbumById(albumId));
        Utils.RefreshAlbumAccessibility(album);
        return album.IsAccessible;
    }

    public static Album AddAlbum(string folderPath, string name, string description, long fileTypes, long smallImageFilter,
        List<string> excludedFolders)
    {
        var album = Album.AddAlbumToDb(folderPath);
        var id = album.Id ?? throw new PhotoLibraryException("New album has no id");
        try
        {
            Album.Edit(id, name, description, fileTypes, smallImageFilter, excludedFolders);
        }
        catch
        {
            try { Album.DeleteFromDb(id); } catch { }
            throw;
        }
        return Album.GetAlbumById(id);
    }

    /// <summary>Edit an album's profile; a scan-scope change first cancels and waits for any running scan.</summary>
    public static async Task<int> EditAlbum(AlbumId id, string name, string description, long fileTypes, long smallImageFilter,
        List<string> excludedFolders)
    {
        var old = Album.GetAlbumById(id);
        bool scopeChanged = old.FileTypes != fileTypes || !old.ExcludedFolders.SequenceEqual(excludedFolders)
                            || old.SmallImageFilter != smallImageFilter;
        using var scopeGuard = scopeChanged ? new Utils.AlbumRemovalGuard(id) : null;
        if (scopeChanged)
        {
            IndexCancellation[id] = true;
            await Utils.WaitForAlbumScanEnd(id);
        }
        return await Task.Run(() =>
        {
            lock (Utils.AlbumSyncLock(id)) return Album.Edit(id, name, description, fileTypes, smallImageFilter, excludedFolders);
        });
    }

    public static List<string> ListSubfolderNames(string path)
    {
        var names = new DirectoryInfo(path).EnumerateDirectories().Select(d => d.Name).ToList();
        names.Sort((x, y) => string.CompareOrdinal(x.ToLowerInvariant(), y.ToLowerInvariant()));
        return names;
    }

    /// <summary>Stop any scan, delete the album from the catalog and drop its thumbnail cache.</summary>
    public static async Task<int> RemoveAlbum(AlbumId id)
    {
        using var removal = new Utils.AlbumRemovalGuard(id);
        IndexCancellation[id] = true;
        await Utils.WaitForAlbumScanEnd(id);
        int result;
        lock (Utils.AlbumSyncLock(id))
            result = Wrap($"Error while removing album with id {id}", () => Album.DeleteFromDb(id));
        Utils.ReleaseAlbumSyncLock(id);

        string libraryId;
        try { libraryId = AppConfig.Load().CurrentLibraryId; } catch { libraryId = "default"; }
        var cacheDir = Wrap("Error while resolving album thumbnail cache path",
            () => Path.Combine(AppConfig.GetAppCacheDir(), libraryId, id.ToString()));
        if (Directory.Exists(cacheDir))
            Wrap("Error while removing album thumbnail cache", () => { Directory.Delete(cacheDir, true); return 0; });
        return result;
    }

    /// <summary>Start indexing an album in the background; progress arrives as index_progress / index_finished events.</summary>
    public static void IndexAlbum(AlbumId albumId, int thumbnailSize, bool preferEmbeddedRaw, string? skipFilePath, bool groupRawJpegPairs)
    {
        IndexCancellation[albumId] = false;
        _ = Task.Run(async () =>
        {
            try { await Utils.IndexAlbumWorker(IndexCancellation, albumId, thumbnailSize, preferEmbeddedRaw, skipFilePath, groupRawJpegPairs); }
            catch (Exception e) { Log.Error($"Error indexing album {albumId}: {e.Message}"); }
        });
    }

    public static void CancelIndexing(AlbumId albumId) => IndexCancellation[albumId] = true;

    // ------------------------------------------------------------------------------------
    // Collections
    // ------------------------------------------------------------------------------------

    public static CollectionAddResult AddFilesToCollection(CollectionId collectionId, List<FileId> fileIds) =>
        Wrap("Error while adding files to collection", () =>
        {
            var (added, skipped) = ACollection.AddFiles(collectionId, fileIds);
            return new CollectionAddResult { Added = added.Count, Skipped = skipped.Count, AddedFileIds = added, SkippedFileIds = skipped };
        });
}
