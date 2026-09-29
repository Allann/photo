using System.Text.Json;
using Microsoft.Data.Sqlite;
using Photo.Library.Core;

namespace Photo.Library.Data;

/// <summary>
/// "Share collection as Series…": a one-off request to make a Series from a local collection, taken as a snapshot of
/// the collection's files in order. It is kept until the files are Live and the Series exists; later changes to the
/// collection never reach it (ADR-0009: no mirroring).
/// </summary>
public sealed record SeriesRequest(long Id, string Name, IReadOnlyList<FileId> FileIds, Guid? SeriesId, string? Error);

/// <summary>Where a Series request stands against the Shares of its files.</summary>
public abstract record SeriesReadiness
{
    /// <summary>Some files are still on their way to Community.</summary>
    public sealed record Waiting : SeriesReadiness;

    /// <summary>Every file is Live: the Series is these Works, in the collection's order.</summary>
    public sealed record Ready(IReadOnlyList<Guid> WorkIds) : SeriesReadiness;

    /// <summary>Some files could not be Shared, so the Series cannot be made as asked.</summary>
    public sealed record Blocked(int FailedFiles) : SeriesReadiness;
}

public static class CommunitySeries
{
    internal static void Migrate21(SqliteConnection conn) => conn.ExecBatch("""
        CREATE TABLE IF NOT EXISTS community_series (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            name TEXT NOT NULL,
            file_ids TEXT NOT NULL,
            series_id TEXT,
            error TEXT,
            created_at INTEGER NOT NULL
        );
        """);

    /// <summary>
    /// Shares every file not already in Community (as a new Work, Exhibited) and records the Series request.
    /// Already-Shared files are reused, not uploaded again. Returns the request and the files newly queued.
    /// </summary>
    public static (SeriesRequest Request, List<FileId> Queued) Request(string name, IReadOnlyList<FileId> orderedFileIds)
    {
        using var conn = Database.Open();
        return Request(conn, name, orderedFileIds);
    }

    internal static (SeriesRequest Request, List<FileId> Queued) Request(SqliteConnection conn, string name, IReadOnlyList<FileId> orderedFileIds)
    {
        var files = orderedFileIds.Distinct().ToList();
        var shared = CommunityShares.All(conn).ToDictionary(s => s.FileId);
        var toShare = files
            .Where(id => shared.GetValueOrDefault(id) is null or { Status: ShareStatus.Failed })
            .Select(id => new ShareRequest(id, new ShareTarget.NewWork(null), Exhibit: true))
            .ToList();
        var queued = CommunityShares.Queue(conn, toShare);

        conn.Exec("INSERT INTO community_series (name, file_ids, created_at) VALUES (?1, ?2, ?3)",
            name.Trim(), JsonSerializer.Serialize(files.Select(f => f.Value)), Time.Now());
        return (Get(conn, conn.LastInsertRowId())!, queued);
    }

    /// <summary>Series requests not yet completed, oldest first.</summary>
    public static List<SeriesRequest> Pending()
    {
        using var conn = Database.Open();
        return Pending(conn);
    }

    internal static List<SeriesRequest> Pending(SqliteConnection conn) =>
        conn.Query("SELECT id, name, file_ids, series_id, error FROM community_series ORDER BY id", FromRow);

    /// <summary>
    /// Waiting while any file is still queued or uploading; Blocked when any could not be Shared; otherwise Ready
    /// with the files' Works in order (a Work appears once). Files no longer Shared at all are left out.
    /// </summary>
    public static SeriesReadiness Readiness(SeriesRequest request, IReadOnlyDictionary<FileId, CommunityShare> shares)
    {
        var mine = request.FileIds.Select(shares.GetValueOrDefault).OfType<CommunityShare>().ToList();
        if (mine.Any(s => s.Status is ShareStatus.Queued or ShareStatus.Uploading)) return new SeriesReadiness.Waiting();
        var failed = mine.Count(s => s.Status == ShareStatus.Failed);
        if (failed > 0) return new SeriesReadiness.Blocked(failed);
        return new SeriesReadiness.Ready(mine.Select(s => s.WorkId).OfType<Guid>().Distinct().ToList());
    }

    /// <summary>Remembers the Series once Community created it, so a retry fills it instead of making another.</summary>
    public static void Created(long requestId, Guid seriesId)
    {
        using var conn = Database.Open();
        conn.Exec("UPDATE community_series SET series_id = ?2, error = NULL WHERE id = ?1", requestId, seriesId.ToString());
    }

    public static void Problem(long requestId, string error)
    {
        using var conn = Database.Open();
        conn.Exec("UPDATE community_series SET error = ?2 WHERE id = ?1", requestId, error);
    }

    /// <summary>The Series is made: the request is done and forgotten.</summary>
    public static void Complete(long requestId)
    {
        using var conn = Database.Open();
        conn.Exec("DELETE FROM community_series WHERE id = ?1", requestId);
    }

    internal static SeriesRequest? Get(SqliteConnection conn, long id) =>
        conn.QueryRowOpt("SELECT id, name, file_ids, series_id, error FROM community_series WHERE id = ?1", FromRow, id);

    static SeriesRequest FromRow(SqliteDataReader r) => new(
        r.L(0),
        r.S(1),
        (JsonSerializer.Deserialize<List<long>>(r.S(2)) ?? []).Select(id => new FileId(id)).ToList(),
        r.SN(3) is { } s ? Guid.Parse(s) : null,
        r.SN(4));
}
