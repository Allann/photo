using System.Text.Json;
using Microsoft.Data.Sqlite;
using Photo.Library.Core;

namespace Photo.Library.Data;

public sealed class Album
{
    public AlbumId? Id { get; set; }
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public DateTimeOffset? CreatedAt { get; set; }
    public DateTimeOffset? ModifiedAt { get; set; }
    public long? DisplayOrderId { get; set; }
    public FileId? CoverFileId { get; set; }
    public string? Description { get; set; }
    public long? Indexed { get; set; }
    public long? Total { get; set; }
    public long? SkippedCount { get; set; }
    public long? SkippedSize { get; set; }
    public long? FailedCount { get; set; }
    public long? FailedSize { get; set; }
    public long? MergedCount { get; set; }
    public long? MergedSize { get; set; }
    public ScanStamp? LastScanTime { get; set; }
    public bool IsAccessible { get; set; } = true;
    /// <summary>Bitmask: 1=photos, 2=videos, 4=RAW.</summary>
    public long FileTypes { get; set; } = 7;
    public long SmallImageFilter { get; set; }
    public List<string> ExcludedFolders { get; set; } = [];

    const string Columns = "id, name, path, created_at, modified_at, display_order_id, cover_file_id, description, indexed, total, skipped_count, skipped_size, failed_count, failed_size, merged_count, merged_size, last_scan_time, file_types, small_image_filter, excluded_folders";

    public bool AllowsFileType(long fileType)
    {
        long bit = fileType switch { 1 => 1, 2 => 2, 3 => 4, _ => 0 };
        return bit == 0 || (FileTypes & bit) != 0;
    }

    public bool ExcludesPath(string path) => PathIsExcluded(Path, ExcludedFolders, path);

    public static bool PathIsExcluded(string root, IReadOnlyList<string> excludedFolders, string path)
    {
        var relative = PathUtil.StripPrefix(path, root);
        if (relative is null || relative.Count == 0) return false;
        var first = relative[0];
        return excludedFolders.Any(f => string.Equals(f, first, StringComparison.Ordinal));
    }

    public static int Edit(AlbumId id, string name, string description, long fileTypes, long smallImageFilter, List<string> excludedFolders)
    {
        if (fileTypes is < 1 or > 7 || smallImageFilter is not (0 or 160 or 320 or 640))
            throw new PhotoLibraryException("Invalid album filters");
        // Only one normal path component is allowed; never accept a relative traversal or glob.
        foreach (var n in excludedFolders)
        {
            if (string.IsNullOrEmpty(n) || n == "." || n == ".." || n.Contains('/') || n.Contains('\\') || n.Contains('\0')
                || System.IO.Path.IsPathRooted(n))
                throw new PhotoLibraryException("Excluded folders must be first-level subfolder names");
        }
        using var conn = Database.Open();
        return EditOn(conn, id, name, description, fileTypes, smallImageFilter, excludedFolders);
    }

    internal static int EditOn(SqliteConnection conn, AlbumId id, string name, string description, long fileTypes,
        long smallImageFilter, List<string> excludedFolders)
    {
        var excluded = JsonSerializer.Serialize(excludedFolders);
        using var tx = conn.Tx();
        int changed = conn.Exec("""
            UPDATE albums SET name=?1, description=?2,
            indexed=CASE WHEN file_types != ?3 OR excluded_folders != ?5 OR COALESCE(small_image_filter, 0) != ?4 THEN 0 ELSE indexed END,
            file_types=?3, small_image_filter=?4, excluded_folders=?5 WHERE id=?6
            """, name, description, fileTypes, smallImageFilter, excluded, id);
        // Pairing is derived state. A retained excluded companion must not still
        // be opened through an included RAW or Live Photo primary.
        conn.Exec("""
            UPDATE afiles SET media_subtype=NULL, live_photo_video_id=NULL
            WHERE folder_id IN (SELECT id FROM afolders WHERE album_id=?1)
            AND ((media_subtype='raw_jpeg_pair' AND (?2 & 5) != 5)
                OR (media_subtype='live_photo' AND (?2 & 3) != 3))
            """, id, fileTypes);
        conn.Exec($"""
            UPDATE afiles AS a SET media_subtype=NULL, live_photo_video_id=NULL
            WHERE folder_id IN (SELECT id FROM afolders WHERE album_id=?1)
            AND live_photo_video_id IS NOT NULL
            AND (NOT ({AFile.AlbumScanPredicate("a")}) OR EXISTS (SELECT 1 FROM afiles companion
                WHERE companion.id=a.live_photo_video_id AND NOT ({AFile.AlbumScanPredicate("companion")})))
            """, id);
        tx.Commit();
        return changed;
    }

    static Album New(string path)
    {
        var info = FileInfoData.Create(path);
        return new Album
        {
            Name = info.FileName,
            Path = info.FilePath,
            CreatedAt = info.Created,
            ModifiedAt = info.Modified,
            Description = "",
            Indexed = 0,
            Total = 0,
            SkippedCount = 0,
            SkippedSize = 0,
            FailedCount = 0,
            FailedSize = 0,
            MergedCount = 0,
            MergedSize = 0,
            LastScanTime = null,
        };
    }

    static Album FromRow(SqliteDataReader r)
    {
        List<string> excluded;
        try { excluded = JsonSerializer.Deserialize<List<string>>(r.S(19)) ?? []; }
        catch { excluded = []; }
        return new Album
        {
            Id = r.Id<AlbumId>(0),
            Name = r.S(1),
            Path = r.S(2),
            CreatedAt = r.TimeN(3),
            ModifiedAt = r.TimeN(4),
            DisplayOrderId = r.LN(5),
            CoverFileId = r.IdN<FileId>(6),
            Description = r.SN(7),
            Indexed = r.LN(8),
            Total = r.LN(9),
            SkippedCount = r.LN(10),
            SkippedSize = r.LN(11),
            FailedCount = r.LN(12),
            FailedSize = r.LN(13),
            MergedCount = r.LN(14),
            MergedSize = r.LN(15),
            LastScanTime = r.ScanN(16),
            IsAccessible = true,
            FileTypes = r.L(17),
            SmallImageFilter = r.LN(18) ?? 0,
            ExcludedFolders = excluded,
        };
    }

    static Album? Fetch(string path)
    {
        using var conn = Database.Open();
        return conn.QueryRowOpt($"SELECT {Columns} FROM albums WHERE path = ?1", FromRow, path);
    }

    void Insert()
    {
        using var conn = Database.Open();
        DisplayOrderId = conn.QueryLong("SELECT COALESCE(MAX(display_order_id), 0) + 1 FROM albums");
        conn.Exec("""
            INSERT INTO albums (name, path, created_at, modified_at, display_order_id, cover_file_id, description, indexed, total, skipped_count, skipped_size, failed_count, failed_size, merged_count, merged_size, last_scan_time, small_image_filter)
            VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9, ?10, ?11, ?12, ?13, ?14, ?15, ?16, 0)
            """, Name, Path, CreatedAt, ModifiedAt, DisplayOrderId, CoverFileId, Description, Indexed, Total,
            SkippedCount, SkippedSize, FailedCount, FailedSize, MergedCount, MergedSize, LastScanTime ?? ScanStamp.Never);
    }

    /// <summary>Add the album into db if not exists.</summary>
    public static Album AddAlbumToDb(string path)
    {
        Album? existing = null;
        try { existing = Fetch(path); } catch { }
        if (existing is not null)
            throw new PhotoLibraryException($"Album '{existing.Name}' with the path '{existing.Path}' already exists.");

        // Reject an album that overlaps an existing album (nested inside it or containing it).
        foreach (var album in GetAllAlbums())
        {
            if (!PathUtil.PathEquals(path, album.Path)
                && (PathUtil.StartsWith(path, album.Path) || PathUtil.StartsWith(album.Path, path)))
                throw new PhotoLibraryException($"Cannot add '{path}': it overlaps the existing album '{album.Name}' ({album.Path}).");
        }

        New(path).Insert();
        return Fetch(path) ?? throw new PhotoLibraryException("Inserted album could not be read back");
    }

    public static int DeleteFromDb(AlbumId id)
    {
        using var conn = Database.Open();
        return conn.Exec("DELETE FROM albums WHERE id = ?1", id);
    }

    public static int ReorderDisplayOrder(List<AlbumDisplayOrder> items)
    {
        int count = items.Count;
        var ids = items.Select(i => i.Id).ToHashSet();
        var orders = items.Select(i => i.DisplayOrder).ToHashSet();
        if (count == 0 || ids.Count != count || orders.Count != count
            || items.Any(i => i.DisplayOrder < 0 || i.DisplayOrder >= count))
            throw new PhotoLibraryException("Invalid album display order");

        using var conn = Database.Open();
        using var tx = conn.Tx();
        long albumCount = conn.QueryLong("SELECT COUNT(*) FROM albums");
        if (albumCount != count) throw new PhotoLibraryException("Album list changed while reordering");
        foreach (var item in items)
        {
            if (conn.Exec("UPDATE albums SET display_order_id = ?1 WHERE id = ?2", item.DisplayOrder, item.Id) != 1)
                throw new PhotoLibraryException("Album not found while reordering");
        }
        tx.Commit();
        return count;
    }

    public static List<Album> GetAllAlbums()
    {
        using var conn = Database.Open();
        return conn.Query($"SELECT {Columns} FROM albums ORDER BY display_order_id ASC", FromRow);
    }

    public static Album GetAlbumById(AlbumId id)
    {
        using var conn = Database.Open();
        return conn.QueryRow($"SELECT {Columns} FROM albums WHERE id = ?1", FromRow, id);
    }

    public static int UpdateColumn(AlbumId id, string column, object? value)
    {
        using var conn = Database.Open();
        return conn.Exec($"UPDATE albums SET {column} = ?1 WHERE id = ?2", value, id);
    }

    public static int UpdateLastScanTime(AlbumId albumId, ScanStamp scanTime) => UpdateColumn(albumId, "last_scan_time", scanTime);

    public static int UpdateLastScanResults(AlbumId albumId, long skippedCount, long skippedSize, long failedCount,
        long failedSize, long mergedCount, long mergedSize)
    {
        using var conn = Database.Open();
        return conn.Exec(
            "UPDATE albums SET skipped_count = ?1, skipped_size = ?2, failed_count = ?3, failed_size = ?4, merged_count = ?5, merged_size = ?6 WHERE id = ?7",
            skippedCount, skippedSize, failedCount, failedSize, mergedCount, mergedSize, albumId);
    }

    /// <summary>Rename the album root metadata and matching folders in one transaction.</summary>
    public static void RenameRootFolder(string oldPath, string newPath)
    {
        var newName = Utils.GetFileName(newPath);
        using var conn = Database.Open();
        using var tx = conn.Tx();
        conn.Exec("UPDATE albums SET path = ?2 WHERE path = ?1", oldPath, newPath);
        conn.Exec("""
            UPDATE afolders
            SET path = CONCAT(?2, SUBSTRING(path, LENGTH(?1) + 1)),
                name = CASE WHEN path = ?1 THEN ?3 ELSE name END
            WHERE path = ?1 OR path LIKE ?4 ESCAPE '\'
            """, oldPath, newPath, newName, SqlPatterns.SubtreeLikePattern(oldPath));
        tx.Commit();
    }

    public static int UpdateProgress(AlbumId id, long indexed, long total)
    {
        using var conn = Database.Open();
        return conn.Exec("UPDATE albums SET indexed = ?1, total = ?2 WHERE id = ?3", indexed, total, id);
    }

    /// <summary>
    /// Keep an album cover when it still refers to a displayable file in that album;
    /// otherwise fall back to the first available file or no cover.
    /// </summary>
    public static void AutoSetCover(AlbumId id)
    {
        using var conn = Database.Open();
        FileId? coverFileId = conn.QueryRow("SELECT cover_file_id FROM albums WHERE id = ?1", r => r.IdN<FileId>(0), id);
        var visibility = AFile.LivePhotoCompanionExclusionCondition() + AFile.AlbumFilterSql("a");

        if (coverFileId is not null)
        {
            var available = conn.QueryLongOpt($"""
                SELECT a.id
                FROM afiles a
                JOIN afolders b ON a.folder_id = b.id
                JOIN athumbs c ON a.id = c.file_id
                WHERE a.id = ?1
                  AND b.album_id = ?2
                  AND (a.file_type IN (1, 2, 3))
                  AND {visibility}
                """, coverFileId, id);
            if (available is not null) return;
        }

        // Choose the first displayable file. A missing candidate intentionally
        // clears the stale cover so the UI uses its default album icon.
        var fileId = conn.QueryLongOpt($"""
            SELECT a.id
            FROM afiles a
            JOIN afolders b ON a.folder_id = b.id
            JOIN athumbs c ON a.id = c.file_id
            WHERE b.album_id = ?1
              AND (a.file_type IN (1, 2, 3))
              AND {visibility}
            ORDER BY a.taken_date ASC
            LIMIT 1
            """, id);
        conn.Exec("UPDATE albums SET cover_file_id = ?1 WHERE id = ?2", fileId, id);
    }

    /// <summary>
    /// Recount files for an album from the database and update stored progress. A completed
    /// album stays completed after file operations; partial scan progress is clamped.
    /// </summary>
    public static Album RecountAlbum(AlbumId id)
    {
        using (var conn = Database.Open())
        {
            long total = conn.QueryLong($"""
                SELECT COUNT(*) FROM afiles a JOIN afolders b ON a.folder_id = b.id
                WHERE b.album_id = ?1 AND {AFile.SearchExclusionCondition("b")} AND {AFile.LivePhotoCompanionExclusionCondition()} AND {AFile.AlbumScanPredicate("a")}
                """, id);
            var (indexed, previousTotal) = conn.QueryRow(
                "SELECT COALESCE(indexed, 0), COALESCE(total, 0) FROM albums WHERE id = ?1",
                r => (r.L(0), r.L(1)), id);
            long nextIndexed = indexed >= previousTotal ? total : Math.Max(Math.Min(indexed, total), 0);
            conn.Exec("UPDATE albums SET total = ?1, indexed = ?2 WHERE id = ?3", total, nextIndexed, id);
        }
        return GetAlbumById(id);
    }

    /// <summary>Count files visible in the current browse filter for every album.</summary>
    public static Dictionary<AlbumId, long> GetVisibleCounts()
    {
        using var conn = Database.Open();
        var query = $"""
            SELECT b.album_id, COUNT(DISTINCT a.id)
            FROM afiles a
            JOIN afolders b ON b.id = a.folder_id
            WHERE {AFile.SearchExclusionCondition("b")} AND {AFile.LivePhotoCompanionExclusionCondition()}{AFile.AlbumFilterSql("a")}{AFile.InaccessibleAlbumFilter("b")}
            GROUP BY b.album_id
            """;
        return conn.Query(query, r => (r.Id<AlbumId>(0), r.L(1))).ToDictionary(p => p.Item1, p => p.Item2);
    }

    public static (long Count, long Size) MergedFileStatsInAlbum(AlbumId albumId)
    {
        using var conn = Database.Open();
        return conn.QueryRow($"""
            SELECT COUNT(*), COALESCE(SUM(companion.size), 0) FROM afiles companion
            WHERE companion.id IN (
                SELECT primary_file.live_photo_video_id FROM afiles primary_file
                WHERE primary_file.live_photo_video_id IS NOT NULL AND {AFile.AlbumScanPredicate("primary_file")}
                  AND folder_id IN (SELECT id FROM afolders WHERE album_id = ?1)
            ) AND companion.folder_id IN (SELECT id FROM afolders WHERE album_id = ?1) AND {AFile.AlbumScanPredicate("companion")}
            """, r => (r.L(0), r.L(1)), albumId);
    }
}

[CamelCase]
public sealed class AlbumDisplayOrder
{
    public AlbumId Id { get; set; }
    public long DisplayOrder { get; set; }
}

public static class SqlPatterns
{
    /// <summary>LIKE pattern matching every descendant path of <paramref name="path"/>.</summary>
    public static string SubtreeLikePattern(string path)
    {
        var sep = PathUtil.Sep;
        var prefix = path.TrimEnd(sep);
        prefix = prefix.Length == 0 ? sep.ToString() : prefix + sep;
        return prefix.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
    }

    public static void PopulateSelectedFileIds(SqliteConnection conn, IReadOnlyList<FileId> fileIds)
    {
        foreach (var chunk in fileIds.Chunk(500))
        {
            var placeholders = string.Join(",", Enumerable.Repeat("(?)", chunk.Length));
            conn.Exec($"INSERT OR IGNORE INTO selected_file_ids (id) VALUES {placeholders}", chunk.Cast<object?>().ToArray());
        }
    }
}
