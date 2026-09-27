using Microsoft.Data.Sqlite;
using Photo.Library.Core;

namespace Photo.Library.Data;

public sealed class AFolder
{
    public FolderId? Id { get; set; }
    public AlbumId AlbumId { get; set; }
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public DateTimeOffset? CreatedAt { get; set; }
    public DateTimeOffset? ModifiedAt { get; set; }
    public bool? IsFavorite { get; set; }
    public bool? IsExcludedFromSearch { get; set; }
    /// <summary>Populated by <see cref="GetFavoriteFolders"/>.</summary>
    public long? FileCount { get; set; }
    /// <summary>Cached direct-subfolder state.</summary>
    public bool? HasSubfolders { get; set; }

    const string Columns = "id, album_id, name, path, created_at, modified_at, is_favorite, COALESCE(is_excluded_from_search, 0), has_subfolders";

    static AFolder FromRow(SqliteDataReader r) => new()
    {
        Id = r.Id<FolderId>(0),
        AlbumId = r.Id<AlbumId>(1),
        Name = r.S(2),
        Path = r.S(3),
        CreatedAt = r.TimeN(4),
        ModifiedAt = r.TimeN(5),
        IsFavorite = r.BN(6),
        IsExcludedFromSearch = r.BN(7),
        HasSubfolders = r.BN(8),
    };

    public static string? MigratePathByInode(AlbumId albumId, string path, long? inode)
    {
        if (inode is null or 0) return null;
        using var conn = Database.Open();
        var oldPath = conn.QueryRowOpt(
            "SELECT path FROM afolders WHERE album_id = ?1 AND inode = ?2 AND path <> ?3",
            r => r.S(0), albumId, inode, path);
        if (oldPath is not null && oldPath != path)
        {
            ApplyPathMigrations(conn, albumId, [(oldPath, path)]);
            return oldPath;
        }
        return null;
    }

    static void ApplyPathMigrations(SqliteConnection conn, AlbumId albumId, List<(string Old, string New)> moves)
    {
        if (moves.Count == 0) return;
        using var tx = conn.Tx();
        var temporary = moves
            .Select((m, index) => (m.Old, m.New, Temp: $"{m.Old}.__lap_move_{albumId}_{index}"))
            .ToList();
        // Apply outer destination paths first so a folder moved into another
        // concurrently moved folder is not removed as stale destination data.
        temporary.Sort((a, b) => a.New.Length.CompareTo(b.New.Length));
        foreach (var (oldPath, _, temp) in temporary)
        {
            conn.Exec("""
                UPDATE afolders
                SET path = CONCAT(?2, SUBSTRING(path, LENGTH(?1) + 1))
                WHERE album_id = ?3
                  AND (path = ?1 OR SUBSTR(path, 1, LENGTH(?1) + 1) = ?1 || ?4)
                """, oldPath, temp, albumId, PathUtil.SepStr);
        }
        foreach (var (_, newPath, temp) in temporary)
        {
            conn.Exec("""
                DELETE FROM afolders
                WHERE album_id = ?1
                  AND (path = ?2 OR SUBSTR(path, 1, LENGTH(?2) + 1) = ?2 || ?3)
                """, albumId, newPath, PathUtil.SepStr);
            conn.Exec("""
                UPDATE afolders
                SET path = CONCAT(?2, SUBSTRING(path, LENGTH(?1) + 1)),
                    name = CASE WHEN path = ?1 THEN ?3 ELSE name END
                WHERE album_id = ?4
                  AND (path = ?1 OR SUBSTR(path, 1, LENGTH(?1) + 1) = ?1 || ?5)
                """, temp, newPath, Utils.GetFileName(newPath), albumId, PathUtil.SepStr);
        }
        tx.Commit();
    }

    /// <summary>
    /// Persist every directory observed during a complete album traversal, so the folder
    /// tree and mtime sync cover empty directories too.
    /// </summary>
    public static void EnsureSubfolderStates(AlbumId albumId, IReadOnlyList<FolderSubfolderState> states)
    {
        if (states.Count == 0) return;
        using var conn = Database.Open();
        using var tx = conn.Tx();
        foreach (var state in states)
        {
            int updated = conn.Exec("""
                UPDATE afolders
                SET modified_at = ?1, has_subfolders = ?2, inode = ?3
                WHERE album_id = ?4 AND path = ?5
                """, state.ModifiedAt, state.HasSubfolders, state.Inode, albumId, state.Path);
            if (updated == 0)
            {
                conn.Exec("""
                    INSERT INTO afolders (
                        album_id, name, path, created_at, modified_at,
                        is_favorite, is_excluded_from_search, has_subfolders, inode
                    )
                    VALUES (?1, ?2, ?3, ?4, ?5, NULL, 0, ?6, ?7)
                    """, albumId, Utils.GetFileName(state.Path), state.Path, state.CreatedAt, state.ModifiedAt,
                    state.HasSubfolders, state.Inode);
            }
        }
        tx.Commit();
    }

    static AFolder New(AlbumId albumId, string folderPath)
    {
        var info = FileInfoData.Create(folderPath);
        return new AFolder
        {
            AlbumId = albumId,
            Name = info.FileName,
            Path = folderPath,
            CreatedAt = info.Created,
            ModifiedAt = DateTimeOffset.UnixEpoch, // force first sync
            IsExcludedFromSearch = false,
        };
    }

    public static AFolder? Fetch(string folderPath)
    {
        using var conn = Database.Open();
        return FetchWithConn(conn, folderPath);
    }

    public static long? GetInode(AlbumId albumId, string folderPath)
    {
        using var conn = Database.Open();
        return conn.QueryRowOpt("SELECT inode FROM afolders WHERE album_id = ?1 AND path = ?2",
            r => r.LN(0), albumId, folderPath);
    }

    public static AFolder? FetchWithConn(SqliteConnection conn, string folderPath) =>
        conn.QueryRowOpt($"SELECT {Columns} FROM afolders WHERE path = ?1", FromRow, folderPath);

    public static AFolder? GetById(FolderId id)
    {
        using var conn = Database.Open();
        return conn.QueryRowOpt($"SELECT {Columns} FROM afolders WHERE id = ?1", FromRow, id);
    }

    public static List<AFolder> GetAll()
    {
        using var conn = Database.Open();
        return conn.Query($"SELECT {Columns} FROM afolders", FromRow);
    }

    void InsertWithConn(SqliteConnection conn) =>
        conn.Exec("""
            INSERT INTO afolders (album_id, name, path, created_at, modified_at, is_favorite, is_excluded_from_search, has_subfolders)
            VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8)
            """, AlbumId, Name, Path, CreatedAt, ModifiedAt, IsFavorite, IsExcludedFromSearch, HasSubfolders);

    /// <summary>Insert the folder to db if not exists.</summary>
    public static AFolder AddToDb(AlbumId albumId, string folderPath)
    {
        using var conn = Database.Open();
        return AddToDbWithConn(conn, albumId, folderPath);
    }

    public static AFolder AddToDbWithConn(SqliteConnection conn, AlbumId albumId, string folderPath)
    {
        AFolder? existing = null;
        try { existing = FetchWithConn(conn, folderPath); } catch { }
        if (existing is not null)
        {
            UpdateInodeWithConn(conn, albumId, folderPath);
            return existing;
        }
        New(albumId, folderPath).InsertWithConn(conn);
        UpdateInodeWithConn(conn, albumId, folderPath);
        return FetchWithConn(conn, folderPath) ?? throw new PhotoLibraryException("Inserted folder could not be read back");
    }

    static void UpdateInodeWithConn(SqliteConnection conn, AlbumId albumId, string folderPath)
    {
        long inode;
        try { inode = FileInfoData.Create(folderPath).Inode; } catch { return; }
        if (inode != 0)
            conn.Exec("UPDATE afolders SET inode = ?1 WHERE album_id = ?2 AND path = ?3", inode, albumId, folderPath);
    }

    static List<string> GetPathsByAlbumId(AlbumId albumId)
    {
        using var conn = Database.Open();
        return conn.Query("SELECT path FROM afolders WHERE album_id = ?1", r => r.S(0), albumId);
    }

    /// <summary>
    /// Remove folders absent from a successful full traversal. Delete only missing roots;
    /// <see cref="DeleteFolder"/> removes each root's descendants too.
    /// </summary>
    public static int DeleteUnseenInAlbum(AlbumId albumId, IReadOnlyList<FolderSubfolderState> seenFolders)
    {
        var album = Album.GetAlbumById(albumId);
        var seen = seenFolders.Select(f => f.Path).ToHashSet();
        var missing = GetPathsByAlbumId(albumId)
            .Where(p => !seen.Contains(p) && !album.ExcludesPath(p))
            .ToList();
        int deleted = 0;
        foreach (var path in MissingFolderRoots(missing)) deleted += DeleteFolder(path);
        return deleted;
    }

    /// <summary>
    /// Remove known direct children of <paramref name="parentPath"/> that were not found by a
    /// successful directory read. Descendants are removed together with their missing root.
    /// </summary>
    public static int DeleteUnseenDirectChildren(AlbumId albumId, string parentPath, HashSet<string> seenPaths)
    {
        var album = Album.GetAlbumById(albumId);
        var missingChildren = GetPathsByAlbumId(albumId)
            .Where(p => PathUtil.Parent(p) is { } parent && PathUtil.PathEquals(parent, parentPath)
                && !seenPaths.Contains(p) && !album.ExcludesPath(p))
            .ToList();

        var folders = GetAll();
        int deleted = 0;
        foreach (var path in missingChildren)
        {
            var descendantPrefix = path + PathUtil.Sep;
            foreach (var folder in folders.Where(f => f.AlbumId == albumId
                && (f.Path == path || f.Path.StartsWith(descendantPrefix, StringComparison.Ordinal))))
            {
                if (folder.Id is not { } folderId) continue;
                foreach (var file in AFile.GetFilesByFolderId(folderId))
                    if (file.Id is { } fileId) AThumb.Delete(fileId);
            }
            deleted += DeleteFolder(path);
        }
        return deleted;
    }

    /// <summary>Move a folder subtree by updating its paths and album ID.</summary>
    public static int MoveFolder(string oldPath, AlbumId newAlbumId, string newPath)
    {
        using var conn = Database.Open();
        return conn.Exec("""
            UPDATE afolders
            SET path = CONCAT(?3, SUBSTRING(path, LENGTH(?1) + 1)), album_id = ?2
            WHERE path = ?1 OR path LIKE ?4 ESCAPE '\'
            """, oldPath, newAlbumId, newPath, SqlPatterns.SubtreeLikePattern(oldPath));
    }

    static void DeleteSubtreeRows(SqliteConnection conn, string path)
    {
        var pattern = SqlPatterns.SubtreeLikePattern(path);
        var ids = conn.Query("SELECT id FROM afolders WHERE path = ?1 OR path LIKE ?2 ESCAPE '\\'",
            r => r.L(0), path, pattern);
        foreach (var folderId in ids) conn.Exec("DELETE FROM afiles WHERE folder_id = ?1", folderId);
        conn.Exec("DELETE FROM afolders WHERE path = ?1 OR path LIKE ?2 ESCAPE '\\'", path, pattern);
    }

    /// <summary>Replace an existing destination subtree and move the source subtree in one transaction.</summary>
    public static int ReplaceMovedFolder(string oldPath, AlbumId newAlbumId, string newPath)
    {
        using var conn = Database.Open();
        using var tx = conn.Tx();
        DeleteSubtreeRows(conn, newPath);
        int result = conn.Exec("""
            UPDATE afolders
            SET path = CONCAT(?3, SUBSTRING(path, LENGTH(?1) + 1)), album_id = ?2
            WHERE path = ?1 OR path LIKE ?4 ESCAPE '\'
            """, oldPath, newAlbumId, newPath, SqlPatterns.SubtreeLikePattern(oldPath));
        tx.Commit();
        return result;
    }

    public static AFolder ReplaceCopiedFolder(AlbumId albumId, string folderPath)
    {
        var folder = New(albumId, folderPath);
        using (var conn = Database.Open())
        {
            using var tx = conn.Tx();
            DeleteSubtreeRows(conn, folderPath);
            conn.Exec("""
                INSERT INTO afolders
                (album_id, name, path, created_at, modified_at, is_favorite, is_excluded_from_search)
                VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7)
                """, folder.AlbumId, folder.Name, folder.Path, folder.CreatedAt, folder.ModifiedAt,
                folder.IsFavorite, folder.IsExcludedFromSearch);
            tx.Commit();
        }
        return Fetch(folderPath) ?? throw new PhotoLibraryException($"Copied folder missing from DB: {folderPath}");
    }

    /// <summary>Delete a folder and all its child folders and files from db.</summary>
    public static int DeleteFolder(string folderPath)
    {
        using var conn = Database.Open();
        using var tx = conn.Tx();
        var pattern = SqlPatterns.SubtreeLikePattern(folderPath);
        var ids = conn.Query("SELECT id FROM afolders WHERE path = ?1 OR path LIKE ?2 ESCAPE '\\'",
            r => r.L(0), folderPath, pattern);
        foreach (var folderId in ids) conn.Exec("DELETE FROM afiles WHERE folder_id = ?1", folderId);
        int result = conn.Exec("DELETE FROM afolders WHERE path = ?1 OR path LIKE ?2 ESCAPE '\\'", folderPath, pattern);
        tx.Commit();
        return result;
    }

    public static int UpdateColumn(FolderId id, string column, object? value)
    {
        using var conn = Database.Open();
        return conn.Exec($"UPDATE afolders SET {column} = ?1 WHERE id = ?2", value, id);
    }

    public static bool? GetIsFavorite(string folderPath)
    {
        using var conn = Database.Open();
        return conn.QueryRow("SELECT is_favorite FROM afolders WHERE path = ?1", r => r.BN(0), folderPath);
    }

    public static bool? GetIsExcludedFromSearch(string folderPath)
    {
        using var conn = Database.Open();
        return conn.TryQueryRow("SELECT COALESCE(is_excluded_from_search, 0) FROM afolders WHERE path = ?1",
            r => r.BN(0), out var value, folderPath) ? value : null;
    }

    public static List<AFolder> GetFavoriteFolders()
    {
        using var conn = Database.Open();
        var sep = PathUtil.SepStr.Replace("'", "''");
        var query = $"""
            SELECT a.id, a.album_id, a.name, a.path, a.created_at, a.modified_at, a.is_favorite,
                EXISTS (
                    SELECT 1 FROM afolders xf
                    WHERE COALESCE(xf.is_excluded_from_search, 0) = 1
                    AND xf.album_id = a.album_id
                    AND (
                        a.path = xf.path
                        OR instr(a.path, xf.path || '{sep}') = 1
                    )
                ),
                (SELECT COUNT(*) FROM afiles f
                 WHERE f.folder_id = a.id AND f.id NOT IN (
                    SELECT live_photo_video_id FROM afiles WHERE live_photo_video_id IS NOT NULL
                 ))
            FROM afolders a
            WHERE a.is_favorite = 1
            ORDER BY a.name
            """;
        return conn.Query(query, r => new AFolder
        {
            Id = r.Id<FolderId>(0),
            AlbumId = r.Id<AlbumId>(1),
            Name = r.S(2),
            Path = r.S(3),
            CreatedAt = r.TimeN(4),
            ModifiedAt = r.TimeN(5),
            IsFavorite = r.BN(6),
            IsExcludedFromSearch = r.BN(7),
            FileCount = r.LN(8),
        });
    }

    static List<string> MissingFolderRoots(List<string> missing)
    {
        missing.Sort((a, b) => a.Length.CompareTo(b.Length));
        var roots = new List<string>();
        foreach (var path in missing)
        {
            if (roots.Any(root => PathUtil.StripPrefix(path, root) is { Count: > 0 })) continue;
            roots.Add(path);
        }
        return roots;
    }
}

public sealed class FolderSubfolderState
{
    public string Path { get; set; } = "";
    public DateTimeOffset? CreatedAt { get; set; }
    public DateTimeOffset? ModifiedAt { get; set; }
    public long? Inode { get; set; }
    public bool HasSubfolders { get; set; }

    public static Dictionary<string, FolderSubfolderState> GetMany(IReadOnlyList<string> paths)
    {
        var states = new Dictionary<string, FolderSubfolderState>();
        if (paths.Count == 0) return states;
        using var conn = Database.Open();
        // Keep each query below SQLite's bound-parameter limit.
        foreach (var chunk in paths.Chunk(500))
        {
            var query = $"""
                SELECT path, modified_at, has_subfolders
                FROM afolders
                WHERE path IN ({Sql.Placeholders(chunk.Length)})
                  AND has_subfolders IS NOT NULL
                """;
            foreach (var state in conn.Query(query, r => new FolderSubfolderState
            {
                Path = r.S(0),
                ModifiedAt = r.TimeN(1),
                HasSubfolders = r.L(2) != 0,
            }, chunk.Cast<object?>().ToArray()))
                states[state.Path] = state;
        }
        return states;
    }

    /// <summary>
    /// Persist state after the directory has been fully scanned. Do not use this for sidebar
    /// probes: advancing modified_at before file sync would make the incremental scanner miss
    /// external file changes.
    /// </summary>
    public static void UpdateAfterScan(AlbumId albumId, IReadOnlyList<FolderSubfolderState> states)
    {
        if (states.Count == 0) return;
        using var conn = Database.Open();
        using var tx = conn.Tx();
        foreach (var s in states)
            conn.Exec("UPDATE afolders SET modified_at = ?1, has_subfolders = ?2 WHERE album_id = ?3 AND path = ?4",
                s.ModifiedAt, s.HasSubfolders, albumId, s.Path);
        tx.Commit();
    }

    /// <summary>Update only the cached tree shape after a folder-only refresh.</summary>
    public static void UpdateSubfolderFlags(AlbumId albumId, IReadOnlyList<(string Path, bool HasSubfolders)> states)
    {
        if (states.Count == 0) return;
        using var conn = Database.Open();
        using var tx = conn.Tx();
        foreach (var (path, has) in states)
            conn.Exec("UPDATE afolders SET has_subfolders = ?1 WHERE album_id = ?2 AND path = ?3", has, albumId, path);
        tx.Commit();
    }
}

public static class FolderScanState
{
    public const string LivePhotoPairing = "live_photo_pairing";
    public const long LivePhotoPairingVersion = 5;

    /// <summary>
    /// Embedded metadata extraction. Migrations queue existing folders by writing a row below
    /// <see cref="ExifMetadataVersion"/>; folders without a row were indexed by the current code.
    /// </summary>
    public const string ExifMetadata = "exif_metadata";
    public const long ExifMetadataVersion = 1;

    /// <summary>Folders with a recorded state below <paramref name="version"/> (no row means up to date).</summary>
    public static List<FolderId> FoldersQueuedBelow(string scanner, long version)
    {
        using var conn = Database.Open();
        return conn.Query("SELECT folder_id FROM folder_scan_state WHERE scanner = ?1 AND version < ?2",
            r => r.Id<FolderId>(0), scanner, version);
    }

    public static HashSet<FolderId> FoldersNeedingVersion(string scanner, long version)
    {
        using var conn = Database.Open();
        return conn.Query("""
            SELECT f.id
            FROM afolders f
            LEFT JOIN folder_scan_state state
              ON state.folder_id = f.id AND state.scanner = ?1
            WHERE COALESCE(state.version, 0) < ?2
            """, r => r.Id<FolderId>(0), scanner, version).ToHashSet();
    }

    public static bool NeedsVersion(FolderId folderId, string scanner, long version)
    {
        using var conn = Database.Open();
        long current = conn.QueryLongOpt("SELECT version FROM folder_scan_state WHERE folder_id = ?1 AND scanner = ?2",
            folderId, scanner) ?? 0;
        return current < version;
    }

    public static void MarkCompleted(FolderId folderId, string scanner, long version)
    {
        using var conn = Database.Open();
        conn.Exec("""
            INSERT INTO folder_scan_state (folder_id, scanner, version, updated_at)
            VALUES (?1, ?2, ?3, ?4)
            ON CONFLICT(folder_id, scanner) DO UPDATE SET
              version = excluded.version,
              updated_at = excluded.updated_at
            """, folderId, scanner, version, ScanStamp.Now());
    }
}
