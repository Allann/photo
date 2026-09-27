using Microsoft.Data.Sqlite;

namespace Photo.Library.Services;

[CamelCase]
public sealed class DedupScanStatus
{
    public string State { get; set; } = "idle";
    public long Processed { get; set; }
    public long Total { get; set; }
    public long Groups { get; set; }
    public bool IsScanning { get; set; }

    public DedupScanStatus Clone() => (DedupScanStatus)MemberwiseClone();
}

[CamelCase]
public sealed class DedupDeleteResult
{
    public List<FileId> DeletedFileIds { get; set; } = [];
    public long DeletedCount { get; set; }
    public long FailedCount { get; set; }
    public List<string> Errors { get; set; } = [];
    public List<FileId> TrashFailedFileIds { get; set; } = [];
}

[CamelCase]
public sealed class DedupDeleteRequest
{
    public List<long>? GroupIds { get; set; }
    public List<FileId>? FileIds { get; set; }
    public bool DeleteAll { get; set; }
    public bool Permanently { get; set; }
}

public sealed class DedupGroup
{
    public long Id { get; set; }
    public string Hash { get; set; } = "";
    public long FileSize { get; set; }
    public long FileCount { get; set; }
    public long TotalSize { get; set; }
    public int Reviewed { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public List<DedupGroupItem> Items { get; set; } = [];
}

public sealed class DedupGroupItem
{
    public long GroupId { get; set; }
    public FileId FileId { get; set; }
    public int IsKeep { get; set; }
    public int IsSelected { get; set; }
    public double Score { get; set; }
    public AFile? File { get; set; }
}

public sealed class DedupOverview
{
    public long TotalGroups { get; set; }
    public long TotalFiles { get; set; }
    public long TotalReclaimableBytes { get; set; }
}

/// <summary>Exact duplicate detection by content hash (BLAKE3).</summary>
public static class Dedup
{
    static readonly object StateLock = new();
    static bool _scanning;
    static volatile bool _cancel;
    static DedupScanStatus _status = new();

    public static DedupScanStatus GetStatus() { lock (StateLock) return _status.Clone(); }
    public static void Cancel() => _cancel = true;

    static void EmitStatus()
    {
        DedupScanStatus snapshot;
        lock (StateLock) snapshot = _status.Clone();
        Events.Emit("dedup-scan-progress", snapshot);
    }

    public static void StartScan(QueryParams? queryParams, CollectionId? collectionId, List<FileId>? fileIds)
    {
        if (fileIds is not null && (collectionId is not null || queryParams is not null))
            throw new PhotoLibraryException("File ID scope cannot be combined with query or collection scope.");
        lock (StateLock)
        {
            if (_scanning) throw new PhotoLibraryException("A deduplication scan is already running.");
            _scanning = true;
            _status = new DedupScanStatus { State = "running", IsScanning = true };
        }
        _cancel = false;
        _ = Task.Run(() =>
        {
            string state;
            try
            {
                ScanAndHash(queryParams, collectionId, fileIds);
                state = _cancel ? "idle" : "finished";
            }
            catch (Exception e)
            {
                Log.Error($"Dedup scan error: {e.Message}");
                state = "error";
            }
            lock (StateLock)
            {
                _status.State = state;
                _status.IsScanning = false;
                _scanning = false;
            }
            EmitStatus();
        });
    }

    static void ScanAndHash(QueryParams? queryParams, CollectionId? collectionId, List<FileId>? fileIds)
    {
        using var conn = Database.Open();
        bool hasScope = collectionId is not null || fileIds is not null || queryParams is not null;
        var files = fileIds is not null ? AFile.GetFilesByIds(fileIds)
            : collectionId is { } cid ? GetFilesByCollection(cid, queryParams)
            : queryParams is not null ? GetFilesByQuery(queryParams)
            : GetFilesBySizes(conn);
        files = FilterSuspiciousFiles(files);
        List<FileId>? scopedIds = hasScope ? files.Where(f => f.Id is not null).Select(f => f.Id!.Value).ToList() : null;
        if (files.Count == 0)
        {
            RebuildDuplicateGroups(conn, scopedIds);
            return;
        }

        lock (StateLock)
        {
            _status.Total = files.Count;
            _status.Processed = 0;
        }
        EmitStatus();

        long processed = 0;
        using (var tx = conn.Tx())
        {
            foreach (var file in files)
            {
                if (_cancel) break;
                var mtime = file.ModifiedAt ?? DateTimeOffset.UnixEpoch;
                bool hashed = conn.TryQueryRow("SELECT mtime FROM file_hashes WHERE file_id = ?1", r => r.Time(0), out var stored, file.Id);
                if ((!hashed || stored != mtime) && file.FilePath is { } path)
                {
                    try
                    {
                        var hash = ComputeBlake3(path);
                        conn.Exec("""
                            INSERT OR REPLACE INTO file_hashes (file_id, hash, file_size, mtime, computed_at)
                             VALUES (?1, ?2, ?3, ?4, ?5)
                            """, file.Id, hash, file.Size, mtime, Time.Now());
                    }
                    catch (IOException e) { Log.Error($"Failed to hash file {path}: {e.Message}"); }
                    catch (UnauthorizedAccessException e) { Log.Error($"Failed to hash file {path}: {e.Message}"); }
                }
                processed++;
                if (processed % 10 == 0)
                {
                    lock (StateLock) _status.Processed = processed;
                    EmitStatus();
                }
            }
            tx.Commit();
        }

        if (!_cancel)
        {
            RebuildDuplicateGroups(conn, scopedIds);
            long groups = 0;
            try { groups = conn.QueryLong("SELECT COUNT(*) FROM duplicate_groups"); } catch { }
            lock (StateLock)
            {
                _status.Processed = processed;
                _status.Groups = groups;
            }
            EmitStatus();
        }
    }

    static string ComputeBlake3(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536);
        using var hasher = Blake3.Hasher.New();
        var buffer = new byte[65536];
        int n;
        while ((n = stream.Read(buffer)) > 0) hasher.Update(buffer.AsSpan(0, n));
        return hasher.Finalize().ToString();
    }

    static List<AFile> GetFilesBySizes(SqliteConnection conn) => conn.Query("""
        SELECT a.id, a.folder_id, a.name, a.size, a.file_type, a.modified_at, a.taken_date, a.created_at,
               f.path || '/' || a.name as file_path
         FROM afiles a
         JOIN afolders f ON a.folder_id = f.id
         WHERE a.id NOT IN (
             SELECT live_photo_video_id FROM afiles WHERE live_photo_video_id IS NOT NULL
         )
         AND a.size IN (
             SELECT size FROM afiles
             WHERE id NOT IN (
                 SELECT live_photo_video_id FROM afiles WHERE live_photo_video_id IS NOT NULL
             )
             GROUP BY size
             HAVING COUNT(size) > 1 AND size > 0
         )
         ORDER BY a.size DESC
        """, r => new AFile
    {
        Id = r.Id<FileId>(0), FolderId = r.Id<FolderId>(1), Name = r.S(2), Size = r.L(3), FileType = r.LN(4), ModifiedAt = r.TimeN(5),
        TakenDate = r.TimeN(6), CreatedAt = r.TimeN(7), FilePath = r.S(8), LastScanTime = null, AlbumVisible = true,
    });

    static List<AFile> Paged(Func<long, long, List<AFile>> fetch)
    {
        var all = new List<AFile>();
        const long chunk = 2000;
        for (long offset = 0; ; offset += chunk)
        {
            var files = fetch(offset, chunk);
            all.AddRange(files);
            if (files.Count < chunk) break;
        }
        return all;
    }

    public static List<AFile> GetFilesByQuery(QueryParams p) => Paged((o, l) => AFile.GetQueryFiles(p, o, l));

    public static List<AFile> GetFilesByCollection(CollectionId collectionId, QueryParams? p)
    {
        if (p is null) throw new PhotoLibraryException("Collection dedup query parameters are required");
        return Paged((o, l) => AFile.GetCollectionFiles(collectionId, p, o, l));
    }

    static List<AFile> FilterSuspiciousFiles(List<AFile> files)
    {
        var counts = files.Where(f => f.Size > 0).GroupBy(f => f.Size).ToDictionary(g => g.Key, g => g.Count());
        return files.Where(f => f.Size > 0 && counts.GetValueOrDefault(f.Size) > 1).ToList();
    }

    static void RebuildDuplicateGroups(SqliteConnection conn, List<FileId>? scopeIds)
    {
        using var tx = conn.Tx();
        conn.Exec("DELETE FROM duplicate_group_items");
        conn.Exec("DELETE FROM duplicate_groups");
        var now = Time.Now();
        if (scopeIds is not null)
        {
            conn.Exec("DROP TABLE IF EXISTS temp_scope_ids");
            conn.Exec("CREATE TEMP TABLE temp_scope_ids (file_id INTEGER PRIMARY KEY)");
            if (scopeIds.Count == 0)
            {
                tx.Commit();
                return;
            }
            foreach (var id in scopeIds) conn.Exec("INSERT OR IGNORE INTO temp_scope_ids (file_id) VALUES (?1)", id);
        }

        var groupQuery = scopeIds is not null
            ? """
              SELECT fh.hash, fh.file_size, COUNT(fh.file_id) as cnt
               FROM file_hashes fh
               JOIN temp_scope_ids ts ON ts.file_id = fh.file_id
               GROUP BY fh.hash, fh.file_size
               HAVING cnt > 1
              """
            : """
              SELECT hash, file_size, COUNT(file_id) as cnt
               FROM file_hashes
               GROUP BY hash, file_size
               HAVING cnt > 1
              """;
        var itemQuery = scopeIds is not null
            ? """
              SELECT a.id, a.taken_date, a.created_at
               FROM file_hashes fh
               JOIN afiles a ON fh.file_id = a.id
               JOIN temp_scope_ids ts ON ts.file_id = a.id
               WHERE fh.hash = ?1 AND fh.file_size = ?2
              """
            : """
              SELECT a.id, a.taken_date, a.created_at
               FROM file_hashes fh
               JOIN afiles a ON fh.file_id = a.id
               WHERE fh.hash = ?1 AND fh.file_size = ?2
              """;

        foreach (var (hash, size, count) in conn.Query(groupQuery, r => (r.S(0), r.L(1), r.L(2))))
        {
            conn.Exec("""
                INSERT INTO duplicate_groups (hash, file_size, file_count, total_size, updated_at)
                 VALUES (?1, ?2, ?3, ?4, ?5)
                """, hash, size, count, size * count, now);
            long groupId = conn.LastInsertRowId();
            var candidates = conn.Query(itemQuery, r => (Id: r.L(0), Taken: r.LN(1) ?? 0, Created: r.LN(2) ?? 0), hash, size);
            // Prefer files with a capture date, then the oldest, then the lowest id.
            candidates.Sort((a, b) =>
            {
                int c = (b.Taken > 0).CompareTo(a.Taken > 0);
                if (c != 0) return c;
                c = a.Created.CompareTo(b.Created);
                return c != 0 ? c : a.Id.CompareTo(b.Id);
            });
            for (int i = 0; i < candidates.Count; i++)
            {
                conn.Exec("""
                    INSERT INTO duplicate_group_items (group_id, file_id, is_keep, is_selected, score)
                     VALUES (?1, ?2, ?3, ?4, ?5)
                    """, groupId, candidates[i].Id, i == 0 ? 1 : 0, 0, (double)(candidates.Count - i));
            }
        }
        tx.Commit();
    }

    public static DedupOverview GetOverview()
    {
        using var conn = Database.Open();
        return conn.QueryRow("""
            SELECT
                COALESCE(COUNT(*), 0),
                COALESCE(SUM(current_file_count - 1), 0),
                COALESCE(SUM((current_file_count - 1) * file_size), 0)
             FROM (
                SELECT file_size,
                       (SELECT COUNT(*)
                        FROM duplicate_group_items
                        WHERE group_id = duplicate_groups.id) AS current_file_count
                FROM duplicate_groups
             )
             WHERE current_file_count > 1
            """, r => new DedupOverview { TotalGroups = r.L(0), TotalFiles = r.L(1), TotalReclaimableBytes = r.L(2) });
    }

    public static List<DedupGroup> ListGroups(long page, long pageSize, string sortBy, string filter)
    {
        using var conn = Database.Open();
        long offset = Math.Max(page - 1, 0) * pageSize;
        var order = sortBy switch
        {
            "size_asc" => "cur_size ASC",
            "count_desc" => "cur_count DESC",
            "count_asc" => "cur_count ASC",
            _ => "cur_size DESC",
        };
        const string hasItems = "(SELECT COUNT(*) FROM duplicate_group_items WHERE group_id = duplicate_groups.id) > 1";
        var where = filter switch
        {
            "unreviewed" => $"WHERE reviewed = 0 AND {hasItems}",
            "reviewed" => $"WHERE reviewed = 1 AND {hasItems}",
            _ => $"WHERE {hasItems}",
        };
        var sql = $"""
            SELECT id, hash, file_size,
                    (SELECT COUNT(*) FROM duplicate_group_items WHERE group_id = duplicate_groups.id) as cur_count,
                    ((SELECT COUNT(*) FROM duplicate_group_items WHERE group_id = duplicate_groups.id) * file_size) as cur_size,
                    reviewed, updated_at
             FROM duplicate_groups
             {where}
             ORDER BY {order}
             {(pageSize == 0 ? "" : "LIMIT ?1 OFFSET ?2")}
            """;
        object?[] args = pageSize == 0 ? [] : [pageSize, offset];
        var groups = conn.Query(sql, r => new DedupGroup
        {
            Id = r.L(0), Hash = r.S(1), FileSize = r.L(2), FileCount = r.L(3), TotalSize = r.L(4), Reviewed = r.I(5), UpdatedAt = r.Time(6),
        }, args);
        foreach (var g in groups) g.Items = GetGroupItems(conn, g.Id);
        return groups;
    }

    static List<DedupGroupItem> GetGroupItems(SqliteConnection conn, long groupId)
    {
        var items = conn.Query("""
            SELECT group_id, file_id, is_keep, is_selected, score
             FROM duplicate_group_items
             WHERE group_id = ?1
             ORDER BY is_keep DESC, score DESC
            """, r => new DedupGroupItem { GroupId = r.L(0), FileId = r.Id<FileId>(1), IsKeep = r.I(2), IsSelected = r.I(3), Score = r.D(4) }, groupId);
        foreach (var item in items)
        {
            try { item.File = AFile.GetFileInfo(item.FileId); } catch { }
        }
        return items;
    }

    public static void SetKeep(long groupId, FileId fileId)
    {
        using var conn = Database.Open();
        using var tx = conn.Tx();
        conn.Exec("UPDATE duplicate_group_items SET is_keep = 0 WHERE group_id = ?1", groupId);
        if (conn.Exec("UPDATE duplicate_group_items SET is_keep = 1 WHERE group_id = ?1 AND file_id = ?2", groupId, fileId) == 0)
            throw new PhotoLibraryException("Item not found in group");
        conn.Exec("UPDATE duplicate_groups SET reviewed = 1 WHERE id = ?1", groupId);
        tx.Commit();
    }

    public static DedupDeleteResult Delete(DedupDeleteRequest request)
    {
        var files = new List<BatchDeleteFile>();
        using (var conn = Database.Open())
        {
            const string select = """
                SELECT a.id, f.path || '/' || a.name
                 FROM duplicate_group_items dgi
                 JOIN afiles a ON dgi.file_id = a.id
                 JOIN afolders f ON a.folder_id = f.id
                """;
            BatchDeleteFile Row(SqliteDataReader r) => new() { FileId = r.Id<FileId>(0), FilePath = r.S(1) };
            if (request.DeleteAll)
            {
                // Only delete non-keep items from groups that still have a keep item.
                files.AddRange(conn.Query($"""
                    {select}
                     WHERE dgi.is_keep = 0
                       AND EXISTS (SELECT 1 FROM duplicate_group_items k
                                   WHERE k.group_id = dgi.group_id AND k.is_keep = 1)
                    """, Row));
            }
            else if (request.FileIds is { } ids)
            {
                foreach (var id in ids) files.AddRange(conn.Query($"{select} WHERE dgi.file_id = ?1 AND dgi.is_keep = 0", Row, id));
            }
            else if (request.GroupIds is { } gids)
            {
                foreach (var gid in gids)
                    files.AddRange(conn.Query($"{select} WHERE dgi.group_id = ?1 AND dgi.is_keep = 0 AND dgi.is_selected = 1", Row, gid));
            }
            else
            {
                files.AddRange(conn.Query($"{select} WHERE dgi.is_keep = 0 AND dgi.is_selected = 1", Row));
            }
        }

        var candidateIds = files.Select(f => f.FileId).ToHashSet();
        var result = FileOperations.DeleteFilesGrouped(files, request.Permanently);
        var failures = new List<string>();
        try
        {
            using var conn = Database.Open();
            conn.Exec("""
                DELETE FROM duplicate_groups
                 WHERE id NOT IN (SELECT DISTINCT group_id FROM duplicate_group_items)
                """);
        }
        catch (Exception e) { failures.Add($"Failed to clean up empty duplicate groups: {e.Message}"); }

        return new DedupDeleteResult
        {
            DeletedFileIds = request.DeleteAll ? [] : result.DeletedFileIds,
            DeletedCount = result.DeletedFileIds.Count(candidateIds.Contains),
            FailedCount = result.FailedCount + failures.Count,
            Errors = failures,
            TrashFailedFileIds = result.TrashFailedFileIds,
        };
    }
}
