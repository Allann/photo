using System.Numerics;
using Microsoft.Data.Sqlite;

namespace Photo.Library.Services;

[CamelCase]
public sealed class SimilarScanStatus
{
    public string State { get; set; } = "idle";
    public string Phase { get; set; } = "idle";
    public string ScopeKey { get; set; } = "";
    public long Current { get; set; }
    public long Total { get; set; }
    public long Groups { get; set; }
    public bool IsScanning { get; set; }

    public SimilarScanStatus Clone() => (SimilarScanStatus)MemberwiseClone();
}

/// <summary>
/// Groups visually similar photos by CLIP embedding. Uses an exact (SIMD, parallel) k-nearest-neighbour
/// search rather than an approximate index, then merges only fully connected sets.
/// </summary>
public static class Similar
{
    const int MaxGroupSize = 64;
    const int TopK = MaxGroupSize - 1;
    const int SqlBatchSize = 900;

    static readonly object StateLock = new();
    static bool _scanning;
    static volatile bool _cancel;
    static SimilarScanStatus _status = new();

    sealed record VectorFile(FileId Id, DateTimeOffset TakenDate, float[] Vector);

    public static SimilarScanStatus GetStatus() { lock (StateLock) return _status.Clone(); }
    public static void Cancel() => _cancel = true;

    static void EmitStatus()
    {
        SimilarScanStatus snapshot;
        lock (StateLock) snapshot = _status.Clone();
        Events.Emit("similar-scan-progress", snapshot);
    }

    static List<AFile> ResolveScope(QueryParams? p, CollectionId? collectionId, List<FileId>? fileIds)
    {
        if (fileIds is not null && (p is not null || collectionId is not null))
            throw new PhotoLibraryException("File ID scope cannot be combined with query or collection scope.");
        if (fileIds is not null) return AFile.GetFilesByIds(fileIds);
        if (collectionId is { } id) return Dedup.GetFilesByCollection(id, p);
        return Dedup.GetFilesByQuery(p ?? throw new PhotoLibraryException("Query required"));
    }

    static HashSet<FileId> ExactDuplicateFileIds(SqliteConnection conn) => conn.Query<FileId>("""
        SELECT DISTINCT i.file_id
         FROM duplicate_group_items i
         WHERE (SELECT COUNT(*) FROM duplicate_group_items WHERE group_id = i.group_id) > 1
        """, r => r.Id<FileId>(0)).ToHashSet();

    static Dictionary<FileId, DateTimeOffset> EligibleDates(IEnumerable<AFile> files)
    {
        var map = new Dictionary<FileId, DateTimeOffset>();
        foreach (var f in files)
            if (f.FileType is 1 or 3 && f.Id is { } id) map[id] = f.TakenDate ?? DateTimeOffset.UnixEpoch;
        return map;
    }

    static List<VectorFile> LoadVectors(SqliteConnection conn, List<AFile> files)
    {
        var duplicates = ExactDuplicateFileIds(conn);
        var dates = EligibleDates(files).Where(kv => !duplicates.Contains(kv.Key)).ToDictionary();
        var vectors = new List<VectorFile>();
        foreach (var chunk in dates.Keys.Chunk(SqlBatchSize))
        {
            var sql = $"SELECT id, embeds FROM afiles WHERE id IN ({string.Join(",", chunk.Select(_ => "?"))}) AND embeds IS NOT NULL";
            foreach (var (id, blob) in conn.Query(sql, r => (r.Id<FileId>(0), r.Blob(1)), chunk.Cast<object?>().ToArray()))
            {
                if (blob is null || blob.Length < 4) continue;
                var v = new float[blob.Length / 4];
                Buffer.BlockCopy(blob, 0, v, 0, v.Length * 4);
                vectors.Add(new VectorFile(id, dates.GetValueOrDefault(id, DateTimeOffset.UnixEpoch), v));
            }
        }
        if (vectors.Count == 0) return vectors;
        int dominant = vectors.GroupBy(v => v.Vector.Length).MaxBy(g => g.Count())!.Key;
        return vectors.Where(v => v.Vector.Length == dominant).ToList();
    }

    public static long EligibleCount(QueryParams? p, CollectionId? collectionId, List<FileId>? fileIds)
    {
        using var conn = Database.Open();
        var duplicates = ExactDuplicateFileIds(conn);
        var files = ResolveScope(p, collectionId, fileIds).Where(f => f.Id is not { } id || !duplicates.Contains(id));
        var ids = EligibleDates(files).Keys.ToList();
        var dimensions = new Dictionary<long, long>();
        foreach (var chunk in ids.Chunk(SqlBatchSize))
        {
            var sql = $"SELECT length(embeds) FROM afiles WHERE id IN ({string.Join(",", chunk.Select(_ => "?"))}) AND embeds IS NOT NULL";
            foreach (var length in conn.Query(sql, r => r.L(0), chunk.Cast<object?>().ToArray()))
                if (length > 0 && length % 4 == 0) dimensions[length] = dimensions.GetValueOrDefault(length) + 1;
        }
        return dimensions.Count == 0 ? 0 : dimensions.Values.Max();
    }

    public static void StartScan(string scopeKey, long sourceVersion, float similarityThreshold, QueryParams? p, CollectionId? collectionId, List<FileId>? fileIds)
    {
        lock (StateLock)
        {
            if (_scanning) throw new PhotoLibraryException("A similar-photo analysis is already running.");
            _scanning = true;
            _status = new SimilarScanStatus { State = "running", Phase = "preparing", ScopeKey = scopeKey, IsScanning = true };
        }
        _cancel = false;
        _ = Task.Run(() =>
        {
            bool ok;
            try
            {
                Scan(scopeKey, sourceVersion, Math.Clamp(similarityThreshold, 0f, 1f), p, collectionId, fileIds);
                ok = true;
            }
            catch (Exception e)
            {
                Log.Error($"Similar scan error: {e.Message}");
                ok = false;
            }
            lock (StateLock)
            {
                _status.State = ok && !_cancel ? "finished" : _cancel ? "idle" : "error";
                _status.IsScanning = false;
                _scanning = false;
            }
            EmitStatus();
        });
    }

    static void Normalize(float[] v)
    {
        float norm = MathF.Sqrt(Dot(v, v));
        if (norm > 0) for (int i = 0; i < v.Length; i++) v[i] /= norm;
    }

    static float Dot(float[] a, float[] b)
    {
        var sa = a.AsSpan();
        var sb = b.AsSpan();
        int n = Math.Min(sa.Length, sb.Length), i = 0;
        var acc = Vector<float>.Zero;
        for (; i <= n - Vector<float>.Count; i += Vector<float>.Count)
            acc += new Vector<float>(sa[i..]) * new Vector<float>(sb[i..]);
        float sum = Vector.Dot(acc, Vector<float>.One);
        for (; i < n; i++) sum += sa[i] * sb[i];
        return sum;
    }

    static void Scan(string scopeKey, long sourceVersion, float threshold, QueryParams? p, CollectionId? collectionId, List<FileId>? fileIds)
    {
        using var conn = Database.Open();
        var vectors = LoadVectors(conn, ResolveScope(p, collectionId, fileIds));
        lock (StateLock)
        {
            _status.Total = vectors.Count;
            _status.Current = 0;
        }
        EmitStatus();
        if (_cancel) return;

        int n = vectors.Count;
        var normalized = vectors.Select(v =>
        {
            var copy = (float[])v.Vector.Clone();
            Normalize(copy);
            return copy;
        }).ToArray();

        // Exact top-K neighbours above the threshold for every vector.
        var neighbours = new List<(int J, float Score)>[n];
        long done = 0;
        Parallel.For(0, n, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, (i, loop) =>
        {
            if (_cancel) { loop.Stop(); return; }
            var best = new PriorityQueue<(int, float), float>();
            var vi = normalized[i];
            for (int j = 0; j < n; j++)
            {
                if (j == i) continue;
                float score = Math.Clamp(Dot(vi, normalized[j]), -1f, 1f);
                if (score < threshold) continue;
                if (best.Count < TopK) best.Enqueue((j, score), score);
                else if (best.TryPeek(out _, out var min) && score > min) best.EnqueueDequeue((j, score), score);
            }
            var list = new List<(int, float)>(best.Count);
            while (best.TryDequeue(out var item, out _)) list.Add(item);
            neighbours[i] = list;
            long count = Interlocked.Increment(ref done);
            if (count % 100 == 0)
            {
                lock (StateLock)
                {
                    _status.Phase = "finding_matches";
                    _status.Current = count;
                }
                EmitStatus();
            }
        });
        if (_cancel) return;

        var pairScores = new Dictionary<(int, int), float>();
        for (int i = 0; i < n; i++)
            foreach (var (j, score) in neighbours[i] ?? [])
                pairScores[(Math.Min(i, j), Math.Max(i, j))] = score;
        float PairScore(int x, int y) => pairScores.GetValueOrDefault((Math.Min(x, y), Math.Max(x, y)));

        // Merge only fully connected sets: a weak A-B-C chain cannot create one group.
        var clusters = Enumerable.Range(0, n).Select(i => new List<int> { i }).ToList();
        var clusterFor = Enumerable.Range(0, n).ToArray();
        var edges = pairScores.Select(kv => (A: kv.Key.Item1, B: kv.Key.Item2, Score: kv.Value)).OrderByDescending(e => e.Score).ToList();
        foreach (var (a, b, _) in edges)
        {
            int ai = clusterFor[a], bi = clusterFor[b];
            if (ai == bi || clusters[ai].Count + clusters[bi].Count > MaxGroupSize) continue;
            if (!clusters[ai].All(x => clusters[bi].All(y => PairScore(x, y) >= threshold))) continue;
            var (target, source) = clusters[ai].Count >= clusters[bi].Count ? (ai, bi) : (bi, ai);
            foreach (var member in clusters[source])
            {
                clusterFor[member] = target;
                clusters[target].Add(member);
            }
            clusters[source] = [];
        }
        if (_cancel) return;

        var now = Time.Now();
        var groups = clusters.Where(g => g.Count > 1).ToList();
        using (var tx = conn.Tx())
        {
            conn.Exec("DELETE FROM similarity_scans");
            conn.Exec("INSERT INTO similarity_scans(scope_key,source_version,status,file_count,group_count,created_at,completed_at) VALUES(?1,?2,'finished',?3,?4,?5,?5)",
                scopeKey, sourceVersion, (long)n, (long)groups.Count, now);
            long scanId = conn.LastInsertRowId();
            foreach (var group in groups)
            {
                var memberScores = group.Select(i => (Index: i, Score: group.Where(j => j != i).Sum(j => PairScore(i, j)) / (group.Count - 1))).ToList();
                int representative = memberScores.MaxBy(m => m.Score).Index;
                var latest = group.Max(i => vectors[i].TakenDate);
                float minScore = memberScores.Aggregate(1f, (acc, m) => Math.Min(acc, m.Score));
                float maxScore = memberScores.Aggregate(0f, (acc, m) => Math.Max(acc, m.Score));
                conn.Exec("INSERT INTO similarity_groups(scan_id,representative_file_id,file_count,latest_taken_date,min_score,max_score) VALUES(?1,?2,?3,?4,?5,?6)",
                    scanId, vectors[representative].Id, (long)group.Count, latest, (double)minScore, (double)maxScore);
                long groupId = conn.LastInsertRowId();
                foreach (var (index, score) in memberScores)
                    conn.Exec("INSERT INTO similarity_group_items(group_id,file_id,score,is_keep) VALUES(?1,?2,?3,?4)",
                        groupId, vectors[index].Id, (double)score, index == representative ? 1L : 0L);
            }
            tx.Commit();
        }
        lock (StateLock)
        {
            _status.Phase = "building_sets";
            _status.Current = _status.Total;
            _status.Groups = groups.Count;
        }
    }

    public static Dictionary<string, object?> ListGroups(string scopeKey, long limit, long offset)
    {
        using var conn = Database.Open();
        long total = conn.QueryLong("""
            SELECT COUNT(*) FROM (
                SELECT g.id
                FROM similarity_groups g
                JOIN similarity_scans s ON s.id = g.scan_id
                JOIN similarity_group_items i ON i.group_id = g.id
                WHERE s.scope_key = ?1
                GROUP BY g.id
                HAVING COUNT(i.file_id) > 1
            )
            """, scopeKey);
        var rows = conn.Query("""
            SELECT g.id,COUNT(i.file_id),g.representative_file_id
             FROM similarity_groups g
             JOIN similarity_scans s ON s.id = g.scan_id
             JOIN similarity_group_items i ON i.group_id = g.id
             WHERE s.scope_key = ?1
             GROUP BY g.id
             HAVING COUNT(i.file_id) > 1
             ORDER BY g.latest_taken_date DESC, g.id DESC LIMIT ?2 OFFSET ?3
            """, r => (r.L(0), r.L(1), r.L(2)), scopeKey, Math.Max(limit, 1), Math.Max(offset, 0));
        var items = rows.Select(row => (object?)new Dictionary<string, object?>
        {
            ["id"] = row.Item1,
            ["file_count"] = row.Item2,
            ["representative"] = AFile.GetFileInfo(new FileId(row.Item3)),
        }).ToList();
        return new Dictionary<string, object?> { ["items"] = items, ["total"] = total };
    }

    public static Dictionary<string, object?> GetOverview(string scopeKey)
    {
        using var conn = Database.Open();
        var (files, size) = conn.QueryRow("""
            SELECT
                COUNT(*),
                COALESCE(SUM(a.size), 0)
             FROM similarity_group_items i
             JOIN similarity_groups g ON g.id = i.group_id
             JOIN similarity_scans s ON s.id = g.scan_id
             JOIN afiles a ON a.id = i.file_id
             WHERE s.scope_key = ?1
               AND (SELECT COUNT(*) FROM similarity_group_items WHERE group_id = i.group_id) > 1
            """, r => (r.L(0), r.L(1)), scopeKey);
        return new Dictionary<string, object?> { ["total_files"] = files, ["total_size"] = size };
    }

    public static Dictionary<string, object?> GetGroup(long groupId, string scopeKey)
    {
        using var conn = Database.Open();
        bool exists = conn.QueryRow("SELECT EXISTS(SELECT 1 FROM similarity_groups g JOIN similarity_scans s ON s.id=g.scan_id WHERE g.id=?1 AND s.scope_key=?2)",
            r => r.B(0), groupId, scopeKey);
        if (!exists) throw new PhotoLibraryException("Similar group is not available in this scope.");
        var items = conn.Query("SELECT file_id, score, is_keep FROM similarity_group_items WHERE group_id=?1 ORDER BY is_keep DESC, score DESC, file_id ASC",
            r => (r.L(0), r.F(1), r.L(2)), groupId)
            .Select(row => (object?)new Dictionary<string, object?>
            {
                ["file_id"] = row.Item1,
                ["score"] = row.Item2,
                ["is_keep"] = row.Item3,
                ["file"] = AFile.GetFileInfo(new FileId(row.Item1)),
            }).ToList();
        return new Dictionary<string, object?> { ["id"] = groupId, ["items"] = items };
    }

    public static void SetKeep(long groupId, FileId fileId, string scopeKey)
    {
        using var conn = Database.Open();
        using var tx = conn.Tx();
        bool exists = conn.QueryRow("SELECT EXISTS(SELECT 1 FROM similarity_group_items i JOIN similarity_groups g ON g.id=i.group_id JOIN similarity_scans s ON s.id=g.scan_id WHERE i.group_id=?1 AND i.file_id=?2 AND s.scope_key=?3)",
            r => r.B(0), groupId, fileId, scopeKey);
        if (!exists) throw new PhotoLibraryException("Similar item is not available in this scope.");
        conn.Exec("UPDATE similarity_group_items SET is_keep=0 WHERE group_id=?1", groupId);
        conn.Exec("UPDATE similarity_group_items SET is_keep=1 WHERE group_id=?1 AND file_id=?2", groupId, fileId);
        conn.Exec("UPDATE similarity_groups SET representative_file_id=?2 WHERE id=?1", groupId, fileId);
        tx.Commit();
    }

    public static bool HasScan(string scopeKey)
    {
        using var conn = Database.Open();
        return conn.QueryRow("SELECT EXISTS(SELECT 1 FROM similarity_scans WHERE scope_key=?1)", r => r.B(0), scopeKey);
    }
}
