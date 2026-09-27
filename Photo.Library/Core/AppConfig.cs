using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Photo.Library.Data;

namespace Photo.Library.Core;

// ============================================================================
// LibraryState sub-structs for per-library config persistence
// ============================================================================

[CamelCase]
public sealed class AlbumState
{
    /// <summary>The selected album; null when none is selected (older configs stored 0).</summary>
    [JsonConverter(typeof(LenientEntityIdJsonConverter<AlbumId>))] public AlbumId? Id { get; set; }
    [JsonConverter(typeof(LenientEntityIdJsonConverter<FolderId>))] public FolderId? FolderId { get; set; }
    public string FolderPath { get; set; } = "";
    public bool Selected { get; set; }
}

[CamelCase]
public sealed class SmartAlbumState
{
    public string Type { get; set; } = "system";
    public JsonNode? Id { get; set; }
}

[CamelCase]
public sealed class SmartAlbumRuleState
{
    public string Id { get; set; } = "";
    public string Field { get; set; } = "";
    public string Operator { get; set; } = "";
    public JsonNode? Value { get; set; }
}

[CamelCase]
public sealed class SmartAlbumQueryState
{
    public int Version { get; set; } = 1;
    public string Match { get; set; } = "all";
    public List<SmartAlbumRuleState> Rules { get; set; } = [];
}

[CamelCase]
public sealed class SmartAlbumSortState
{
    public long Type { get; set; }
    public long Order { get; set; } = 1;
}

[CamelCase]
public sealed class SmartAlbumGroupState
{
    public long Type { get; set; }
}

[CamelCase]
public sealed class CustomSmartAlbumState
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Source { get; set; } = "rules";
    public SmartAlbumQueryState Query { get; set; } = new();
    public SmartAlbumSortState Sort { get; set; } = new();
    public SmartAlbumGroupState Group { get; set; } = new();
    [JsonConverter(typeof(LenientEntityIdJsonConverter<FileId>))] public FileId? CoverFileId { get; set; }
    public long? Count { get; set; }
    [JsonConverter(typeof(UnixSecondsJsonConverter))] public DateTimeOffset CreatedAt { get; set; }
    [JsonConverter(typeof(UnixSecondsJsonConverter))] public DateTimeOffset UpdatedAt { get; set; }
}

[CamelCase]
public sealed class LibraryPanelState
{
    public string Item { get; set; } = "all-files";
    public string? SmartId { get; set; }
    public bool RatingsExpanded { get; set; } = true;
    public bool CullingExpanded { get; set; } = true;
    public bool SubjectsExpanded { get; set; } = true;
    /// <summary>Subject categories whose sub-subjects are shown.</summary>
    public List<string> ExpandedSubjects { get; set; } = [];
}

[CamelCase]
public sealed class RatingState
{
    public int? Item { get; set; }
}

[CamelCase]
public sealed class CullingState
{
    public string Item { get; set; } = "pick";
}

[CamelCase]
public sealed class TagState
{
    [JsonConverter(typeof(LenientEntityIdJsonConverter<TagId>))] public TagId? Id { get; set; }
    [JsonConverter(typeof(LenientEntityIdJsonConverter<TagGroupId>))] public TagGroupId? GroupId { get; set; }
    [JsonConverter(typeof(LenientEntityIdListJsonConverter<TagGroupId>))] public List<TagGroupId> CollapsedGroupIds { get; set; } = [];
}

[CamelCase]
public sealed class CalendarState
{
    public int? Year { get; set; }
    public int? Month { get; set; }
    public int? Date { get; set; }
}

[CamelCase]
public sealed class CameraState
{
    public string? Make { get; set; }
    public string? Model { get; set; }
    public string? LensMake { get; set; }
    public string? LensModel { get; set; }
}

[CamelCase]
public sealed class LocationState
{
    public string? Cc { get; set; }
    public string? Admin1 { get; set; }
    public string? Name { get; set; }
}

[CamelCase]
public sealed class SearchState
{
    public int SearchType { get; set; }
    public string SearchText { get; set; } = "";
    /// <summary>Entries are either a legacy plain string or {text, fileId, count}.</summary>
    public List<JsonNode?> SearchHistory { get; set; } = [];
    public int SearchHistoryIndex { get; set; }
    public List<long> SimilarImageHistory { get; set; } = [];
    public int SimilarImageHistoryIndex { get; set; }
    public string FileName { get; set; } = "";
}

[CamelCase]
public sealed class CollectionState
{
    [JsonConverter(typeof(LenientEntityIdJsonConverter<CollectionId>))] public CollectionId? SelectedId { get; set; }
}

[CamelCase]
public sealed class DestFolderState
{
    [JsonConverter(typeof(LenientEntityIdJsonConverter<AlbumId>))] public AlbumId? AlbumId { get; set; }
    [JsonConverter(typeof(LenientEntityIdJsonConverter<FolderId>))] public FolderId? FolderId { get; set; }
    public string? FolderPath { get; set; }
    public bool Selected { get; set; }
}

[CamelCase]
public sealed class IndexState
{
    public int Status { get; set; }
    [JsonConverter(typeof(LenientEntityIdListJsonConverter<AlbumId>))] public List<AlbumId> AlbumQueue { get; set; } = [];
    [JsonConverter(typeof(LenientEntityIdListJsonConverter<AlbumId>))] public List<AlbumId> PausedAlbumIds { get; set; } = [];
    public string AlbumName { get; set; } = "";
    public long Indexed { get; set; }
    public long Total { get; set; }
}

[CamelCase]
public sealed class PersonState
{
    [JsonConverter(typeof(LenientEntityIdJsonConverter<PersonId>))] public PersonId? Id { get; set; }
    public string? Name { get; set; }
}

/// <summary>Per-library state that persists across sessions.</summary>
[CamelCase]
public sealed class LibraryState
{
    public LibraryPanelState Library { get; set; } = new();
    public AlbumState Album { get; set; } = new();
    public SmartAlbumState SmartAlbum { get; set; } = new();
    public List<CustomSmartAlbumState> SmartAlbums { get; set; } = [];
    public RatingState Rating { get; set; } = new();
    public CullingState Culling { get; set; } = new();
    public TagState Tag { get; set; } = new();
    public CalendarState Calendar { get; set; } = new();
    public CameraState Camera { get; set; } = new();
    public LocationState Location { get; set; } = new();
    public PersonState Person { get; set; } = new();
    public CollectionState Collection { get; set; } = new();
    public SearchState Search { get; set; } = new();
    public DestFolderState DestFolder { get; set; } = new();
    public IndexState Index { get; set; } = new();
}

// ============================================================================
// Library and AppConfig structs
// ============================================================================

/// <summary>Library entry in the config.</summary>
public sealed class Library
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    [JsonConverter(typeof(UnixSecondsJsonConverter))] public DateTimeOffset CreatedAt { get; set; }
    public LibraryState State { get; set; } = new();
    public bool Hidden { get; set; }
}

/// <summary>App configuration stored in app-config.json.</summary>
public sealed class AppConfigData
{
    public bool Debug { get; set; }
    public long LastSelectedItemIndex { get; set; } = -1;
    public string? DbStorageDir { get; set; }
    public string CurrentLibraryId { get; set; } = "default";
    public List<Library> Libraries { get; set; } = [];

    public static AppConfigData CreateDefault() => new()
    {
        Libraries =
        [
            new Library { Id = "default", Name = "Default Library", CreatedAt = Time.Now() },
        ],
    };
}

[CamelCase]
public sealed class LibraryInfo
{
    public long DbFileSize { get; set; }
    public string DbFilePath { get; set; } = "";
    public long FileCount { get; set; }
    public long TotalSize { get; set; }
    public long ThumbCacheSize { get; set; }
}

/// <summary>App configuration management: app-config.json for multi-library support.</summary>
public static class AppConfig
{
    /// <summary>
    /// Folder name under the platform data/cache directories. Distinct from the
    /// original app's identifier so both editions can run side by side.
    /// </summary>
    public const string AppIdentifier = "photo.library";

    static readonly object ConfigIoLock = new();

    static string AppDataFolderName =>
#if PHOTO_LIBRARY_DEBUG
        AppIdentifier + ".debug";
#else
        AppIdentifier;
#endif

    /// <summary>Platform local data directory (dirs::data_local_dir).</summary>
    public static string GetAppDataDir()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);
        if (string.IsNullOrEmpty(root))
            throw new PhotoLibraryException("Failed to get the local AppData directory");
        return Path.Combine(root, AppDataFolderName);
    }

    /// <summary>
    /// Cache directory for app-managed temporary data (dirs::cache_dir).
    /// macOS: ~/Library/Caches/{id}; Windows: %LOCALAPPDATA%\{id}; Linux: ~/.cache/{id}
    /// </summary>
    public static string GetAppCacheDir()
    {
        string root;
        if (OperatingSystem.IsWindows())
            root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        else if (OperatingSystem.IsMacOS())
            root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Caches");
        else
        {
            var xdg = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
            root = !string.IsNullOrEmpty(xdg) && Path.IsPathRooted(xdg)
                ? xdg
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache");
        }
        if (string.IsNullOrEmpty(root))
            throw new PhotoLibraryException("Failed to get the local cache directory");
        return Path.Combine(root, AppDataFolderName);
    }

    public static string GetLibrariesDir()
    {
        var dir = Path.Combine(GetAppDataDir(), "libraries");
        try { Directory.CreateDirectory(dir); }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to create libraries directory: {e.Message}"); }
        return dir;
    }

    public static string GetConfigFilePath()
    {
        var dir = GetAppDataDir();
        try { Directory.CreateDirectory(dir); }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to create AppData directory: {e.Message}"); }
        return Path.Combine(dir, "app-config.json");
    }

    /// <summary>Load app config from file, create default if not exists.</summary>
    public static AppConfigData Load()
    {
        lock (ConfigIoLock) return LoadLocked();
    }

    static AppConfigData LoadLocked()
    {
        var configPath = GetConfigFilePath();
        if (!File.Exists(configPath))
        {
            var created = AppConfigData.CreateDefault();
            SaveLocked(created);
            return created;
        }

        // Retry briefly in case another process is atomically replacing the file.
        string? lastErr = null;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            string content;
            try { content = File.ReadAllText(configPath); }
            catch (Exception e) { throw new PhotoLibraryException($"Failed to read config file: {e.Message}"); }

            try
            {
                var config = Json.Deserialize<AppConfigData>(content)
                    ?? throw new JsonException("config is null");
                return config;
            }
            catch (JsonException parseErr)
            {
                // Handle rare corruption patterns (e.g. concatenated JSON objects).
                if (ParseFirstJsonObject(content) is { } first)
                {
                    try { SaveLocked(first); } catch { /* keep going with the parsed config */ }
                    return first;
                }
                lastErr = $"Failed to parse config file: {parseErr.Message}";
                Thread.Sleep(30);
            }
        }

        // Keep the bad file for diagnosis and recover as much as possible.
        string backupMsg;
        try { backupMsg = $" Backed up to '{BackupCorruptConfig(configPath)}'."; }
        catch (Exception e) { backupMsg = $" Backup failed: {e.Message}."; }
        var parseMsg = lastErr ?? "Failed to parse config file";

        try
        {
            var recovered = RecoverAppConfigFromLibraryDbs();
            Log.Error($"{parseMsg}{backupMsg} Recovered app config from existing library database files.");
            SaveLocked(recovered);
            return recovered;
        }
        catch (Exception recoverErr)
        {
            Log.Error($"{parseMsg}{backupMsg} Failed to recover from library DB files: {recoverErr.Message}. Falling back to default config.");
            var config = AppConfigData.CreateDefault();
            SaveLocked(config);
            return config;
        }
    }

    public static void Save(AppConfigData config)
    {
        lock (ConfigIoLock) SaveLocked(config);
    }

    static void SaveLocked(AppConfigData config)
    {
        var path = GetConfigFilePath();
        var content = Json.SerializePretty(config);
        try { WriteAtomic(path, content); }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to write config file: {e.Message}"); }
    }

    static AppConfigData? ParseFirstJsonObject(string content)
    {
        try
        {
            var reader = new Utf8JsonReader(System.Text.Encoding.UTF8.GetBytes(content),
                new JsonReaderOptions { AllowMultipleValues = true });
            return JsonSerializer.Deserialize<AppConfigData>(ref reader, Json.Options);
        }
        catch { return null; }
    }

    public static void WriteAtomic(string path, string content)
    {
        var parent = Path.GetDirectoryName(path) ?? throw new PhotoLibraryException("Config path has no parent directory");
        Directory.CreateDirectory(parent);
        var tmpPath = Path.Combine(parent,
            $".{Path.GetFileName(path)}.tmp-{Environment.ProcessId}-{DateTime.UtcNow.Ticks}");
        using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(content);
            fs.Write(bytes);
            fs.Flush(flushToDisk: true);
        }
        try
        {
            File.Move(tmpPath, path, overwrite: true);
        }
        catch (Exception renameErr)
        {
            try { File.Delete(tmpPath); } catch { }
            throw new PhotoLibraryException($"Failed to atomically replace config file: {renameErr.Message}");
        }
    }

    static string BackupCorruptConfig(string path)
    {
        var parent = Path.GetDirectoryName(path)!;
        var stem = Path.GetFileNameWithoutExtension(path);
        var backup = Path.Combine(parent, $"{stem}-corrupt-{Time.Now().ToUnixTimeSeconds()}.json");
        try { File.Move(path, backup); }
        catch
        {
            try { File.Copy(path, backup); }
            catch (Exception e) { throw new PhotoLibraryException($"Failed to backup corrupted config file: {e.Message}"); }
        }
        return backup;
    }

    static AppConfigData RecoverAppConfigFromLibraryDbs()
    {
        var libDir = GetLibrariesDir();
        var libraries = new List<Library>();
        var now = Time.Now();
        foreach (var path in Directory.EnumerateFiles(libDir))
        {
            if (!string.Equals(Path.GetExtension(path), ".db", StringComparison.Ordinal)) continue;
            var id = Path.GetFileNameWithoutExtension(path);
            if (string.IsNullOrWhiteSpace(id)) continue;
            var name = id == "default" ? "Default Library" : $"Library {new string(id.Take(8).ToArray())}";
            DateTimeOffset createdAt;
            try { createdAt = Utils.ToTimestamp(File.GetCreationTimeUtc(path)) ?? now; }
            catch { createdAt = now; }
            libraries.Add(new Library { Id = id, Name = name, CreatedAt = createdAt });
        }
        if (libraries.Count == 0) throw new PhotoLibraryException("No library database files found");
        libraries.Sort((a, b) => a.CreatedAt.CompareTo(b.CreatedAt));
        var current = libraries.Any(l => l.Id == "default") ? "default" : libraries[0].Id;
        return new AppConfigData { CurrentLibraryId = current, Libraries = libraries };
    }

    public static Library AddLibrary(string name)
    {
        var config = Load();
        if (config.Libraries.Any(l => l.Name == name))
            throw new PhotoLibraryException("Library name already exists");
        var library = new Library { Id = Guid.NewGuid().ToString(), Name = name, CreatedAt = Time.Now() };
        config.Libraries.Add(library);
        Save(config);
        return library;
    }

    public static void EditLibrary(string id, string newName)
    {
        var config = Load();
        if (config.Libraries.Any(l => l.Name == newName && l.Id != id))
            throw new PhotoLibraryException("Library name already exists");
        var lib = config.Libraries.FirstOrDefault(l => l.Id == id) ?? throw new PhotoLibraryException("Library not found");
        lib.Name = newName;
        Save(config);
    }

    /// <summary>Remove a library (also deletes the database file and thumbnail cache).</summary>
    public static void RemoveLibrary(string id)
    {
        var config = Load();
        if (config.Libraries.Count <= 1) throw new PhotoLibraryException("Cannot remove the last library");
        int removed = config.Libraries.RemoveAll(l => l.Id == id);
        if (removed == 0) throw new PhotoLibraryException("Library not found");
        if (config.CurrentLibraryId == id) config.CurrentLibraryId = config.Libraries[0].Id;
        Save(config);

        var dbPath = Storage.GetLibraryDbPath(id);
        SqliteConnection.ClearAllPools();
        foreach (var p in new[] { dbPath, Path.ChangeExtension(dbPath, "db-wal"), Path.ChangeExtension(dbPath, "db-shm") })
        {
            try { if (File.Exists(p)) File.Delete(p); } catch { }
        }
        var thumbCacheDir = Path.Combine(GetAppCacheDir(), id);
        try { if (Directory.Exists(thumbCacheDir)) Directory.Delete(thumbCacheDir, recursive: true); } catch { }
    }

    public static void SwitchLibrary(string id)
    {
        var config = Load();
        if (!config.Libraries.Any(l => l.Id == id)) throw new PhotoLibraryException("Library not found");
        config.CurrentLibraryId = id;
        Save(config);
    }

    public static LibraryInfo GetLibraryInfo(string id)
    {
        var dbPath = Storage.GetLibraryDbPath(id);
        long dbFileSize = File.Exists(dbPath) ? new FileInfo(dbPath).Length : 0;
        long fileCount = 0, totalSize = 0;
        try
        {
            using var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath }.ToString());
            conn.Open();
            (fileCount, totalSize) = conn.QueryRow("SELECT COUNT(id), COALESCE(SUM(size), 0) FROM afiles",
                r => (r.L(0), r.L(1)));
        }
        catch { /* missing tables or unreadable db count as empty */ }
        return new LibraryInfo
        {
            DbFileSize = dbFileSize,
            DbFilePath = dbPath,
            FileCount = fileCount,
            TotalSize = totalSize,
            ThumbCacheSize = GetThumbCacheSize(id),
        };
    }

    static long GetThumbCacheSize(string libraryId)
    {
        string cacheRoot;
        try { cacheRoot = Path.Combine(GetAppCacheDir(), libraryId); } catch { return 0; }
        if (!Directory.Exists(cacheRoot)) return 0;
        long total = 0;
        try
        {
            foreach (var f in Directory.EnumerateFiles(cacheRoot, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
            {
                var ext = Path.GetExtension(f);
                if (ext is not (".jpg" or ".png")) continue;
                try { total += new FileInfo(f).Length; } catch { }
            }
        }
        catch { }
        return total;
    }

    public static void SaveLibraryState(string id, LibraryState state)
    {
        var config = Load();
        var lib = config.Libraries.FirstOrDefault(l => l.Id == id) ?? throw new PhotoLibraryException("Library not found");
        lib.State = state;
        Save(config);
    }

    public static LibraryState GetLibraryState(string id)
    {
        var config = Load();
        var lib = config.Libraries.FirstOrDefault(l => l.Id == id) ?? throw new PhotoLibraryException("Library not found");
        return lib.State;
    }

    public static LibraryState GetCurrentLibraryState()
    {
        var config = Load();
        return config.Libraries.FirstOrDefault(l => l.Id == config.CurrentLibraryId)?.State
            ?? throw new PhotoLibraryException("Library not found");
    }

    public static void HideLibrary(string id, bool hidden)
    {
        var config = Load();
        var lib = config.Libraries.FirstOrDefault(l => l.Id == id) ?? throw new PhotoLibraryException("Library not found");
        lib.Hidden = hidden;
        Save(config);
    }

    public static void ReorderLibraries(List<string> ids)
    {
        var config = Load();
        var map = config.Libraries.ToDictionary(l => l.Id);
        var reordered = new List<Library>();
        foreach (var id in ids)
            if (map.Remove(id, out var lib)) reordered.Add(lib);
        // Append any remaining libraries (safe fallback if the frontend sent a partial list).
        reordered.AddRange(config.Libraries.Where(l => map.ContainsKey(l.Id)));
        config.Libraries = reordered;
        Save(config);
    }
}
