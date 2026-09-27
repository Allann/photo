using System.IO.Compression;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Photo.Library.Data;

namespace Photo.Library.Core;

[CamelCase]
public sealed class DbStorageInfo
{
    public string LibraryId { get; set; } = "";
    public string LibraryName { get; set; } = "";
    public long DbFileSize { get; set; }
}

[CamelCase]
public sealed class BackupResult
{
    public string FilePath { get; set; } = "";
    public long FileSize { get; set; }
    public int LibraryCount { get; set; }
    public List<string> LibraryNames { get; set; } = [];
}

[CamelCase]
public sealed class BackupMetaLibrary
{
    public string Name { get; set; } = "";
    public long DbSize { get; set; }
}

[CamelCase]
public sealed class BackupMetaData
{
    [JsonConverter(typeof(UnixSecondsJsonConverter))] public DateTimeOffset CreatedAt { get; set; }
    public List<BackupMetaLibrary> Libraries { get; set; } = [];
}

[CamelCase]
public sealed class RestoreSelection
{
    public string LibraryName { get; set; } = "";
    public bool ShouldRename { get; set; }
}

[CamelCase]
public sealed class RestoreResult
{
    public int RestoredCount { get; set; }
    public List<string> RestoredNames { get; set; } = [];
}

/// <summary>Database storage, backup, and restore operations.</summary>
public static class Storage
{
    static int _migrationInProgress;

    sealed class MigrationGuard : IDisposable
    {
        public MigrationGuard()
        {
            if (Interlocked.CompareExchange(ref _migrationInProgress, 1, 0) != 0)
                throw new PhotoLibraryException("Database storage migration is already in progress.");
        }
        public void Dispose() => Interlocked.Exchange(ref _migrationInProgress, 0);
    }

    public static bool IsDbMigrationInProgress => Volatile.Read(ref _migrationInProgress) != 0;

    static string GetDbStorageDirFromConfig(AppConfigData config)
    {
        if (config.DbStorageDir is { } dir)
        {
            try { Directory.CreateDirectory(dir); }
            catch (Exception e) { throw new PhotoLibraryException($"Failed to create database storage directory: {e.Message}"); }
            return dir;
        }
        return AppConfig.GetLibrariesDir();
    }

    static string GetLibraryDbPathFromConfig(AppConfigData config, string libraryId) =>
        Path.Combine(GetDbStorageDirFromConfig(config), $"{libraryId}.db");

    public static string GetDbStorageDir() => GetDbStorageDirFromConfig(AppConfig.Load());

    public static bool IsUsingCustomDbStorage() => AppConfig.Load().DbStorageDir is not null;

    public static string GetLibraryDbPath(string libraryId)
    {
        if (IsDbMigrationInProgress) throw new PhotoLibraryException("Database storage migration is in progress.");
        return GetLibraryDbPathFromConfig(AppConfig.Load(), libraryId);
    }

    public static string GetCurrentDbPath()
    {
        if (IsDbMigrationInProgress) throw new PhotoLibraryException("Database storage migration is in progress.");
        var config = AppConfig.Load();
        return GetLibraryDbPathFromConfig(config, config.CurrentLibraryId);
    }

    static void CheckpointDb(string path)
    {
        if (!File.Exists(path)) return;
        using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            DefaultTimeout = 5,
            Pooling = false,
        }.ToString());
        conn.Open();
        try
        {
            conn.QueryRow("PRAGMA wal_checkpoint(TRUNCATE)", _ => 0);
        }
        catch (Exception truncateErr)
        {
            Log.Error($"Failed to checkpoint database with mode TRUNCATE: {truncateErr.Message}");
            try { conn.QueryRow("PRAGMA wal_checkpoint(RESTART)", _ => 0); }
            catch (Exception e) { throw new PhotoLibraryException($"Failed to checkpoint database with mode RESTART: {e.Message}"); }
        }
    }

    static string Canonical(string dir)
    {
        try { return Path.TrimEndingDirectorySeparator(Path.GetFullPath(new DirectoryInfo(dir).ResolveLinkTarget(true)?.FullName ?? dir)); }
        catch { return Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir)); }
    }

    static string MoveAllDatabases(AppConfigData config, string currentDir, string targetDir, string? newStorageDir)
    {
        foreach (var library in config.Libraries)
        {
            var source = GetLibraryDbPathFromConfig(config, library.Id);
            var target = Path.Combine(targetDir, $"{library.Id}.db");
            if (!File.Exists(source)) continue;
            CheckpointDb(source);
            try { if (File.Exists(target)) File.Delete(target); }
            catch (Exception e) { throw new PhotoLibraryException($"Failed to replace existing target database: {e.Message}"); }
            try { File.Copy(source, target); }
            catch (Exception e) { throw new PhotoLibraryException($"Failed to migrate database '{library.Name}': {e.Message}"); }
        }

        config.DbStorageDir = newStorageDir;
        AppConfig.Save(config);
        SqliteConnection.ClearAllPools();

        foreach (var library in config.Libraries)
        {
            foreach (var suffix in new[] { ".db", ".db-wal", ".db-shm" })
            {
                var p = Path.Combine(currentDir, library.Id + suffix);
                try { if (File.Exists(p)) File.Delete(p); } catch { }
            }
        }
        return Canonical(targetDir);
    }

    public static string ChangeDbStorageDir(string newDir)
    {
        using var guard = new MigrationGuard();
        var config = AppConfig.Load();
        try { Directory.CreateDirectory(newDir); }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to create target database directory: {e.Message}"); }

        var currentDir = GetDbStorageDirFromConfig(config);
        var targetCanon = Canonical(newDir);
        if (string.Equals(Canonical(currentDir), targetCanon, PathComparison)) return targetCanon;

        SqliteConnection.ClearAllPools();
        return MoveAllDatabases(config, currentDir, newDir, targetCanon);
    }

    public static string ResetDbStorageDir()
    {
        using var guard = new MigrationGuard();
        var config = AppConfig.Load();
        var targetDir = AppConfig.GetLibrariesDir();
        var currentDir = GetDbStorageDirFromConfig(config);
        var targetCanon = Canonical(targetDir);
        if (string.Equals(Canonical(currentDir), targetCanon, PathComparison))
        {
            config.DbStorageDir = null;
            AppConfig.Save(config);
            return targetCanon;
        }
        SqliteConnection.ClearAllPools();
        return MoveAllDatabases(config, currentDir, targetDir, null);
    }

    static StringComparison PathComparison =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    // ============================================================================
    // Backup / Restore
    // ============================================================================

    public static List<DbStorageInfo> GetDbStorageInfo()
    {
        var config = AppConfig.Load();
        return config.Libraries.Select(lib =>
        {
            var p = GetLibraryDbPathFromConfig(config, lib.Id);
            return new DbStorageInfo
            {
                LibraryId = lib.Id,
                LibraryName = lib.Name,
                DbFileSize = File.Exists(p) ? new FileInfo(p).Length : 0,
            };
        }).ToList();
    }

    public static BackupResult BackupDatabases(List<string> libraryIds, string destPath)
    {
        using var guard = new MigrationGuard();
        var config = AppConfig.Load();
        var selected = libraryIds
            .Select(id => config.Libraries.FirstOrDefault(l => l.Id == id))
            .Where(l => l is not null).Cast<Library>().ToList();
        if (selected.Count == 0) throw new PhotoLibraryException("No libraries selected for backup.");

        foreach (var lib in selected) CheckpointDb(GetLibraryDbPathFromConfig(config, lib.Id));

        var info = new JsonObject
        {
            ["createdAt"] = Time.Now().ToUnixTimeSeconds(),
            ["libraries"] = new JsonArray(selected.Select(lib =>
            {
                var p = GetLibraryDbPathFromConfig(config, lib.Id);
                long size = File.Exists(p) ? new FileInfo(p).Length : 0;
                return (JsonNode)new JsonObject { ["name"] = lib.Name, ["dbSize"] = size };
            }).ToArray()),
        };

        var names = new List<string>();
        try
        {
            using (var fs = new FileStream(destPath, FileMode.Create, FileAccess.Write))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                WriteEntry(zip, "backup-info.json", Encoding.UTF8.GetBytes(info.ToJsonString(Json.Pretty)));
                var configPath = AppConfig.GetConfigFilePath();
                if (File.Exists(configPath))
                    WriteEntry(zip, "app-config.json", File.ReadAllBytes(configPath));

                foreach (var lib in selected)
                {
                    var dbPath = GetLibraryDbPathFromConfig(config, lib.Id);
                    if (!File.Exists(dbPath)) continue;
                    byte[] content;
                    try
                    {
                        using var src = new FileStream(dbPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        using var ms = new MemoryStream();
                        src.CopyTo(ms);
                        content = ms.ToArray();
                    }
                    catch (Exception e) { throw new PhotoLibraryException($"Failed to read database '{lib.Name}': {e.Message}"); }
                    WriteEntry(zip, $"{SanitizeFilename(lib.Name)}.db", content);
                    names.Add(lib.Name);
                }
            }
        }
        catch (PhotoLibraryException) { throw; }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to create backup file: {e.Message}"); }

        return new BackupResult
        {
            FilePath = destPath,
            FileSize = new FileInfo(destPath).Length,
            LibraryCount = names.Count,
            LibraryNames = names,
        };
    }

    static void WriteEntry(ZipArchive zip, string name, byte[] content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var s = entry.Open();
        s.Write(content);
    }

    public static BackupMetaData ParseBackupFile(string path)
    {
        ZipArchive archive;
        try { archive = ZipFile.OpenRead(path); }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to read backup zip: {e.Message}"); }
        using (archive)
        {
            var entry = archive.GetEntry("backup-info.json")
                ?? throw new PhotoLibraryException("Invalid backup file: missing backup-info.json");
            using var reader = new StreamReader(entry.Open());
            var content = reader.ReadToEnd();
            try { return Json.Deserialize<BackupMetaData>(content) ?? throw new PhotoLibraryException("empty"); }
            catch (Exception e) { throw new PhotoLibraryException($"Failed to parse backup-info.json: {e.Message}"); }
        }
    }

    public static RestoreResult RestoreDatabases(string backupPath, List<RestoreSelection> selections)
    {
        using var guard = new MigrationGuard();
        var config = AppConfig.Load();

        var dbEntries = new Dictionary<string, byte[]>();
        try
        {
            using var archive = ZipFile.OpenRead(backupPath);
            foreach (var entry in archive.Entries)
            {
                if (!entry.FullName.EndsWith(".db", StringComparison.Ordinal)) continue;
                var libName = entry.FullName[..^3];
                using var s = entry.Open();
                using var ms = new MemoryStream();
                s.CopyTo(ms);
                dbEntries[libName] = ms.ToArray();
            }
        }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to read backup zip: {e.Message}"); }

        var restored = new List<string>();
        var existing = config.Libraries.Select(l => l.Name).ToHashSet();
        foreach (var selection in selections)
        {
            var zipName = SanitizeFilename(selection.LibraryName);
            if (!dbEntries.Remove(zipName, out var content)) continue;
            var finalName = selection.ShouldRename
                ? ResolveUniqueName(selection.LibraryName, existing)
                : selection.LibraryName;
            var libId = Guid.NewGuid().ToString();
            var dbPath = GetLibraryDbPathFromConfig(config, libId);
            Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
            try { File.WriteAllBytes(dbPath, content); }
            catch (Exception e) { throw new PhotoLibraryException($"Failed to write database file for '{finalName}': {e.Message}"); }
            config.Libraries.Add(new Library { Id = libId, Name = finalName, CreatedAt = Time.Now() });
            existing.Add(finalName);
            restored.Add(finalName);
        }

        AppConfig.Save(config);
        return new RestoreResult { RestoredCount = restored.Count, RestoredNames = restored };
    }

    static string SanitizeFilename(string name)
    {
        var sb = new StringBuilder(name.Length);
        foreach (var c in name)
            sb.Append(char.IsLetterOrDigit(c) || c is '-' or '_' or ' ' or '.' ? c : '_');
        return sb.ToString().Trim();
    }

    static string ResolveUniqueName(string name, HashSet<string> existing)
    {
        if (!existing.Contains(name)) return name;
        for (int i = 1; i <= 999; i++)
        {
            var candidate = $"{name} ({i})";
            if (!existing.Contains(candidate)) return candidate;
        }
        return $"{name} ({Random.Shared.Next(ushort.MaxValue)})";
    }
}
