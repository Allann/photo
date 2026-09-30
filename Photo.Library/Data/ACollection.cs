using Microsoft.Data.Sqlite;
using Photo.Library.Core;

namespace Photo.Library.Data;

[CamelCase]
public sealed class ACollection
{
    public CollectionId Id { get; set; }
    public string Name { get; set; } = "";
    public long SortOrder { get; set; }
    public long Count { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    /// <summary>Null for a Member's own collection; <see cref="CommunityShares.CollectionKind"/> for the Community Collection.</summary>
    public string? Kind { get; set; }
    /// <summary>A system collection: no rename, delete, clear, or manual add/remove.</summary>
    public bool IsProtected => Kind is not null;

    static ACollection FromRow(SqliteDataReader r) => new()
    {
        Id = r.Id<CollectionId>(0),
        Name = r.S(1),
        SortOrder = r.L(2),
        Count = r.L(3),
        CreatedAt = r.Time(4),
        UpdatedAt = r.Time(5),
        Kind = r.SN(6),
    };

    static void EnsureExists(SqliteConnection conn, CollectionId id)
    {
        if (conn.QueryLongOpt("SELECT id FROM acollections WHERE id = ?1", id) is null)
            throw new PhotoLibraryException("Collection not found");
    }

    /// <summary>The Community Collection changes only through Community sharing.</summary>
    static void EnsureEditable(SqliteConnection conn, CollectionId id)
    {
        if (conn.QueryRowOpt("SELECT kind FROM acollections WHERE id = ?1", r => r.SN(0), id) is not null)
            throw new PhotoLibraryException("The Community collection is managed by Community sharing");
    }

    static void EnsureNameAvailable(SqliteConnection conn, string name, CollectionId? excludeId)
    {
        if (conn.QueryLongOpt("SELECT id FROM acollections WHERE name = ?1 COLLATE NOCASE AND (?2 IS NULL OR id != ?2)",
                name, excludeId) is not null)
            throw new PhotoLibraryException("A collection with this name already exists");
    }

    /// <summary>Collection counts are populated lazily after explicit sidebar activation.</summary>
    public static List<ACollection> List()
    {
        using var conn = Database.Open();
        return conn.Query("""
            SELECT id, name, sort_order, 0 AS count, created_at, updated_at, kind
            FROM acollections
            ORDER BY sort_order ASC, id ASC
            """, FromRow);
    }

    /// <summary>Count visible files for every collection in one grouped query.</summary>
    public static Dictionary<CollectionId, long> GetCounts()
    {
        using var conn = Database.Open();
        var query = $"""
            SELECT cf.collection_id, COUNT(DISTINCT a.id)
            FROM acollections_files cf
            JOIN afiles a ON a.id = cf.file_id
            JOIN afolders b ON b.id = a.folder_id
            WHERE {AFile.LivePhotoCompanionExclusionCondition()}{AFile.AlbumFilterSql("a")}{AFile.InaccessibleAlbumFilter("b")} AND {AFile.SearchExclusionCondition("b")}
            GROUP BY cf.collection_id
            """;
        return conn.Query(query, r => (r.Id<CollectionId>(0), r.L(1))).ToDictionary(p => p.Item1, p => p.Item2);
    }

    public static ACollection Create(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0) throw new PhotoLibraryException("Collection name cannot be empty");
        CollectionId id;
        using (var conn = Database.Open())
        {
            EnsureNameAvailable(conn, trimmed, null);
            long sortOrder = conn.QueryLong("SELECT COALESCE(MAX(sort_order), -1) + 1 FROM acollections");
            var now = Time.Now();
            conn.Exec("INSERT INTO acollections (name, sort_order, created_at, updated_at) VALUES (?1, ?2, ?3, ?4)",
                trimmed, sortOrder, now, now);
            id = new CollectionId(conn.LastInsertRowId());
        }
        return Get(id);
    }

    public static ACollection Get(CollectionId id)
    {
        using var conn = Database.Open();
        return conn.QueryRow("""
            SELECT c.id, c.name, c.sort_order, COUNT(a.id) AS count, c.created_at, c.updated_at, c.kind
            FROM acollections c
            LEFT JOIN acollections_files cf ON cf.collection_id = c.id
            LEFT JOIN afiles a ON a.id = cf.file_id
                AND a.id NOT IN (
                    SELECT live_photo_video_id FROM afiles WHERE live_photo_video_id IS NOT NULL
                )
            WHERE c.id = ?1
            GROUP BY c.id
            """, FromRow, id);
    }

    /// <summary>The collection's images (JPG, HEIC, RAW…; not videos) in the order they were added: its order for a Series.</summary>
    public static List<FileId> ImageFileIds(CollectionId id)
    {
        using var conn = Database.Open();
        return ImageFileIds(conn, id);
    }

    internal static List<FileId> ImageFileIds(SqliteConnection conn, CollectionId id) => conn.Query("""
        SELECT cf.file_id FROM acollections_files cf
        JOIN afiles a ON a.id = cf.file_id
        WHERE cf.collection_id = ?1 AND a.file_type IN (1, 3)
        ORDER BY cf.added_at, cf.rowid
        """, r => r.Id<FileId>(0), id);

    public static int Rename(CollectionId id, string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0) throw new PhotoLibraryException("Collection name cannot be empty");
        using var conn = Database.Open();
        EnsureEditable(conn, id);
        EnsureNameAvailable(conn, trimmed, id);
        int changed = conn.Exec("UPDATE acollections SET name = ?1, updated_at = ?2 WHERE id = ?3", trimmed, Time.Now(), id);
        return changed == 0 ? throw new PhotoLibraryException("Collection not found") : changed;
    }

    public static int Delete(CollectionId id)
    {
        using var conn = Database.Open();
        EnsureEditable(conn, id);
        int changed = conn.Exec("DELETE FROM acollections WHERE id = ?1", id);
        return changed == 0 ? throw new PhotoLibraryException("Collection not found") : changed;
    }

    public static int Reorder(List<ACollectionOrder> items)
    {
        using var conn = Database.Open();
        using var tx = conn.Tx();
        var now = Time.Now();
        int changed = 0;
        foreach (var item in items)
            changed += conn.Exec("UPDATE acollections SET sort_order = ?1, updated_at = ?2 WHERE id = ?3", item.SortOrder, now, item.Id);
        tx.Commit();
        return changed;
    }

    public static (List<FileId> Added, List<FileId> Skipped) AddFiles(CollectionId collectionId, List<FileId> fileIds)
    {
        var unique = fileIds.Distinct().ToList();
        if (unique.Count == 0) return ([], []);

        using var conn = Database.Open();
        EnsureExists(conn, collectionId);
        EnsureEditable(conn, collectionId);

        var existing = new HashSet<FileId>();
        foreach (var chunk in unique.Chunk(900))
        {
            var args = new List<object?> { collectionId };
            args.AddRange(chunk.Cast<object?>());
            existing.UnionWith(conn.Query(
                $"SELECT file_id FROM acollections_files WHERE collection_id = ?1 AND file_id IN ({string.Join(",", chunk.Select((_, i) => "?" + (i + 2)))})",
                r => r.Id<FileId>(0), args.ToArray()));
        }

        var newIds = unique.Where(id => !existing.Contains(id)).ToList();
        var skipped = unique.Where(existing.Contains).ToList();
        if (newIds.Count == 0) return ([], skipped);

        using var tx = conn.Tx();
        var now = Time.Now();
        var added = new List<FileId>();
        foreach (var fileId in newIds)
        {
            if (conn.Exec("""
                INSERT OR IGNORE INTO acollections_files (collection_id, file_id, added_at)
                SELECT ?1, id, ?3 FROM afiles WHERE id = ?2
                """, collectionId, fileId, now) > 0)
                added.Add(fileId);
        }
        conn.Exec("UPDATE acollections SET updated_at = ?1 WHERE id = ?2", now, collectionId);
        tx.Commit();
        return (added, skipped);
    }

    public static int RemoveFiles(CollectionId collectionId, List<FileId> fileIds)
    {
        var unique = fileIds.ToHashSet();
        if (unique.Count == 0) return 0;
        using var conn = Database.Open();
        EnsureExists(conn, collectionId);
        EnsureEditable(conn, collectionId);
        using var tx = conn.Tx();
        var now = Time.Now();
        int changed = 0;
        foreach (var fileId in unique)
            changed += conn.Exec("DELETE FROM acollections_files WHERE collection_id = ?1 AND file_id = ?2", collectionId, fileId);
        conn.Exec("UPDATE acollections SET updated_at = ?1 WHERE id = ?2", now, collectionId);
        tx.Commit();
        return changed;
    }

    public static int Clear(CollectionId collectionId)
    {
        using var conn = Database.Open();
        EnsureExists(conn, collectionId);
        EnsureEditable(conn, collectionId);
        int changed = conn.Exec("DELETE FROM acollections_files WHERE collection_id = ?1", collectionId);
        conn.Exec("UPDATE acollections SET updated_at = ?1 WHERE id = ?2", Time.Now(), collectionId);
        return changed;
    }

    public static List<AFileCollection> ForFile(FileId fileId)
    {
        using var conn = Database.Open();
        return conn.Query("""
            SELECT c.id, c.name
            FROM acollections_files cf
            JOIN acollections c ON c.id = cf.collection_id
            WHERE cf.file_id = ?1
            ORDER BY c.sort_order ASC, c.id ASC
            """, r => new AFileCollection { Id = r.Id<CollectionId>(0), Name = r.S(1) }, fileId);
    }

    public static List<ACollectionSelectionCount> GetSelectionCounts(List<FileId> fileIds)
    {
        if (fileIds.Count == 0) return [];
        using var conn = Database.Open();
        using var tx = conn.Tx();
        conn.Exec("CREATE TEMP TABLE IF NOT EXISTS selected_file_ids (id INTEGER PRIMARY KEY)");
        conn.Exec("DELETE FROM selected_file_ids");
        SqlPatterns.PopulateSelectedFileIds(conn, fileIds);
        var counts = conn.Query("""
            SELECT cf.collection_id, COUNT(*)
            FROM acollections_files cf
            INNER JOIN selected_file_ids selected ON selected.id = cf.file_id
            GROUP BY cf.collection_id
            """, r => new ACollectionSelectionCount { CollectionId = r.Id<CollectionId>(0), Count = r.L(1) });
        conn.Exec("DELETE FROM selected_file_ids");
        tx.Commit();
        return counts;
    }
}

[CamelCase]
public sealed class ACollectionOrder
{
    public CollectionId Id { get; set; }
    public long SortOrder { get; set; }
}

[CamelCase]
public sealed class AFileCollection
{
    public CollectionId Id { get; set; }
    public string Name { get; set; } = "";
}

public sealed class ACollectionSelectionCount
{
    public CollectionId CollectionId { get; set; }
    public long Count { get; set; }
}
