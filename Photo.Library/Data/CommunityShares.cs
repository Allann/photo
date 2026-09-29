using System.Text.Json;
using Microsoft.Data.Sqlite;
using Photo.Library.Core;

namespace Photo.Library.Data;

/// <summary>Where a Share of a local file stands (see CONTEXT.md: Share, Community Collection).</summary>
public enum ShareStatus { Queued, Uploading, Live, Failed }

/// <summary>What a Share creates in Community: a new Work, or a new Version of a Work the Member chose.</summary>
public abstract record ShareTarget
{
    /// <summary>A new Work, with an optional Shooting Context.</summary>
    public sealed record NewWork(string? ShootingContext) : ShareTarget;

    /// <summary>The next Version of an existing Work, with an optional Version Note.</summary>
    public sealed record NewVersion(Guid WorkId, string? VersionNote) : ShareTarget;

    internal static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <summary>A Post to make of the shared Version in one Group, with that Group's flags.</summary>
public sealed record GroupPost(Guid GroupId, bool OwnerApproved, bool CritiqueRequested);

/// <summary>Everything the Member chose for one file in the Share dialog.</summary>
public sealed record ShareRequest(FileId FileId, ShareTarget Target, bool Exhibit = false, IReadOnlyList<GroupPost>? Posts = null)
{
    public IReadOnlyList<GroupPost> Posts { get; init; } = Posts ?? [];
}

/// <summary>
/// What Community last reported about a Live Share's Work and Version (ADR-0009 status read-back).
/// <see cref="CritiquesSeen"/> is how many of the Critiques the Member has already acknowledged.
/// </summary>
public sealed record HostedState(bool Exhibited, int Posts, int Critiques, int CritiquesSeen)
{
    public static readonly HostedState Unknown = new(false, 0, 0, 0);
    public int NewCritiques => Math.Max(0, Critiques - CritiquesSeen);
}

/// <summary>
/// The local record of one Share: which file, what the Member asked for, the key that makes a retried upload safe,
/// and what Community answered. One record per file, pointing at the latest Version the file was Shared as; the file
/// itself is never touched. <see cref="Error"/> on a Live Share is a follow-through problem (an Exhibit or Post
/// Community refused); the Version itself is in Community.
/// </summary>
public sealed record CommunityShare(
    FileId FileId,
    Guid ShareKey,
    ShareStatus Status,
    ShareTarget Target,
    bool Exhibit,
    IReadOnlyList<GroupPost> Posts,
    Guid? WorkId,
    Guid? VersionId,
    string? Error,
    int Attempts,
    DateTimeOffset QueuedAt,
    DateTimeOffset? LiveAt,
    HostedState Hosted)
{
    /// <summary>A new-Work Share with nothing else asked for (tests and simple callers).</summary>
    public static CommunityShare Simple(FileId fileId, ShareStatus status, Guid? workId = null, Guid? versionId = null, int attempts = 1) =>
        new(fileId, Guid.NewGuid(), status, new ShareTarget.NewWork(null), false, [], workId, versionId, null, attempts,
            DateTimeOffset.UtcNow, null, HostedState.Unknown);
}

/// <summary>Community's answer for one Work the Member owns: Exhibited, and per Version its Posts and Critiques.</summary>
public sealed record HostedWork(Guid WorkId, bool Exhibited, IReadOnlyList<HostedVersion> Versions);

public sealed record HostedVersion(Guid VersionId, int Posts, int Critiques, IReadOnlyList<HostedGroup> Groups);

/// <summary>A Group the Version is Posted in (only Groups the Member still belongs to).</summary>
public sealed record HostedGroup(Guid GroupId, string Name);

/// <summary>What one status read-back changed locally.</summary>
public sealed record SyncOutcome(int Updated, int Removed);

/// <summary>
/// Share records and the protected Community Collection. The collection holds exactly the files with a share
/// record; it can only change through these methods, never by rename, delete, or dragging files in.
/// </summary>
public static class CommunityShares
{
    public const string CollectionKind = "community";
    public const string CollectionName = "Community";

    internal const string SchemaSql = """
        CREATE TABLE IF NOT EXISTS community_shares (
            file_id INTEGER PRIMARY KEY,
            share_key TEXT NOT NULL UNIQUE,
            status TEXT NOT NULL,
            shooting_context TEXT,
            work_id TEXT,
            version_id TEXT,
            error TEXT,
            attempts INTEGER NOT NULL DEFAULT 0,
            queued_at INTEGER NOT NULL,
            live_at INTEGER,
            FOREIGN KEY (file_id) REFERENCES afiles(id) ON DELETE CASCADE
        );
        CREATE INDEX IF NOT EXISTS idx_community_shares_status ON community_shares(status);
        """;

    /// <summary>
    /// Catalog migration 21: the Share dialog's choices (Version target, Exhibit, Posts), the hosted status read
    /// back from Community, Community Tags, and Series shared from a collection.
    /// </summary>
    internal static void Migrate21(SqliteConnection conn)
    {
        foreach (var (column, definition) in new[]
        {
            ("target_work_id", "TEXT"),
            ("version_note", "TEXT"),
            ("exhibit", "INTEGER NOT NULL DEFAULT 0"),
            ("posts", "TEXT"),
            ("hosted_exhibited", "INTEGER NOT NULL DEFAULT 0"),
            ("hosted_posts", "INTEGER NOT NULL DEFAULT 0"),
            ("hosted_critiques", "INTEGER NOT NULL DEFAULT 0"),
            ("critiques_seen", "INTEGER NOT NULL DEFAULT 0"),
        })
        {
            if (!Migration.TableHasColumn(conn, "community_shares", column))
                conn.Exec($"ALTER TABLE community_shares ADD COLUMN {column} {definition}");
        }
        CommunityTags.Migrate21(conn);
        CommunitySeries.Migrate21(conn);
    }

    const string Columns = """
        file_id, share_key, status, shooting_context, work_id, version_id, error, attempts, queued_at, live_at,
        target_work_id, version_note, exhibit, posts, hosted_exhibited, hosted_posts, hosted_critiques, critiques_seen
        """;

    static CommunityShare FromRow(SqliteDataReader r) => new(
        r.Id<FileId>(0),
        Guid.Parse(r.S(1)),
        Enum.Parse<ShareStatus>(r.S(2)),
        r.SN(10) is { } target ? new ShareTarget.NewVersion(Guid.Parse(target), r.SN(11)) : new ShareTarget.NewWork(r.SN(3)),
        r.B(12),
        r.SN(13) is { } posts ? JsonSerializer.Deserialize<List<GroupPost>>(posts) ?? [] : [],
        r.SN(4) is { } w ? Guid.Parse(w) : null,
        r.SN(5) is { } v ? Guid.Parse(v) : null,
        r.SN(6),
        r.I(7),
        r.Time(8),
        r.TimeN(9),
        new HostedState(r.B(14), r.I(15), r.I(16), r.I(17)));

    /// <summary>Queues files as new Works with one optional Shooting Context (the simple Share).</summary>
    public static List<FileId> Queue(IReadOnlyCollection<FileId> fileIds, string? shootingContext) =>
        Queue(fileIds.Select(id => new ShareRequest(id, new ShareTarget.NewWork(shootingContext))).ToList());

    /// <summary>
    /// Queues each file as the Member chose. A file on its way already is skipped. A Failed Share is queued again
    /// with its original key, so a retry cannot duplicate anything. A Live file is Shared again with a new key (as a
    /// new Version, or a new Work if the Member chose that). Returns the files queued.
    /// </summary>
    public static List<FileId> Queue(IReadOnlyCollection<ShareRequest> requests)
    {
        using var conn = Database.Open();
        return Queue(conn, requests);
    }

    internal static List<FileId> Queue(SqliteConnection conn, IReadOnlyCollection<FileId> fileIds, string? shootingContext) =>
        Queue(conn, fileIds.Select(id => new ShareRequest(id, new ShareTarget.NewWork(shootingContext))).ToList());

    internal static List<FileId> Queue(SqliteConnection conn, IReadOnlyCollection<ShareRequest> requests)
    {
        using var tx = conn.Tx();
        var collection = EnsureCollection(conn);
        var now = Time.Now();
        var queued = new List<FileId>();
        foreach (var request in requests.DistinctBy(r => r.FileId))
        {
            var existing = Get(conn, request.FileId);
            if (existing is { Status: ShareStatus.Queued or ShareStatus.Uploading }) continue;
            var (context, targetWork, note) = TargetColumns(request.Target);
            var posts = request.Posts.Count == 0 ? null : JsonSerializer.Serialize(request.Posts);

            if (existing is null)
            {
                if (conn.Exec("""
                    INSERT INTO community_shares (file_id, share_key, status, shooting_context, attempts, queued_at,
                        target_work_id, version_note, exhibit, posts)
                    SELECT id, ?2, 'Queued', ?3, 0, ?4, ?5, ?6, ?7, ?8 FROM afiles WHERE id = ?1
                    """, request.FileId, Guid.NewGuid().ToString(), context, now, targetWork, note, request.Exhibit, posts) == 0)
                    continue;
            }
            else
            {
                // Failed keeps its key (nothing was created); Live gets a new one (this is a further Share).
                var key = existing.Status == ShareStatus.Failed ? existing.ShareKey : Guid.NewGuid();
                conn.Exec("""
                    UPDATE community_shares SET status = 'Queued', share_key = ?2, error = NULL, attempts = 0, queued_at = ?3,
                        shooting_context = ?4, target_work_id = ?5, version_note = ?6, exhibit = ?7, posts = ?8
                    WHERE file_id = ?1
                    """, request.FileId, key.ToString(), now, context, targetWork, note, request.Exhibit, posts);
            }
            conn.Exec("INSERT OR IGNORE INTO acollections_files (collection_id, file_id, added_at) VALUES (?1, ?2, ?3)",
                collection, request.FileId, now);
            queued.Add(request.FileId);
        }
        conn.Exec("UPDATE acollections SET updated_at = ?1 WHERE id = ?2", now, collection);
        tx.Commit();
        return queued;
    }

    static (string? Context, string? TargetWork, string? Note) TargetColumns(ShareTarget target) => target switch
    {
        ShareTarget.NewWork w => (ShareTarget.Clean(w.ShootingContext), null, null),
        ShareTarget.NewVersion v => (null, v.WorkId.ToString(), ShareTarget.Clean(v.VersionNote)),
        _ => throw new ArgumentOutOfRangeException(nameof(target)),
    };

    /// <summary>Sends every Failed Share again with its original key and choices; returns how many.</summary>
    public static int RetryFailed()
    {
        using var conn = Database.Open();
        return RetryFailed(conn);
    }

    internal static int RetryFailed(SqliteConnection conn) =>
        conn.Exec("UPDATE community_shares SET status = 'Queued', error = NULL, attempts = 0 WHERE status = 'Failed'");

    /// <summary>The oldest Share waiting to upload, marked Uploading so it is taken once; null when none wait.</summary>
    public static CommunityShare? TakeNext()
    {
        using var conn = Database.Open();
        return TakeNext(conn);
    }

    internal static CommunityShare? TakeNext(SqliteConnection conn)
    {
        using var tx = conn.Tx(immediate: true);
        var next = conn.QueryRowOpt($"SELECT {Columns} FROM community_shares WHERE status = 'Queued' ORDER BY queued_at, file_id LIMIT 1", FromRow);
        if (next is null) return null;
        conn.Exec("UPDATE community_shares SET status = 'Uploading', attempts = attempts + 1 WHERE file_id = ?1", next.FileId);
        tx.Commit();
        return next with { Status = ShareStatus.Uploading, Attempts = next.Attempts + 1 };
    }

    /// <summary>After a restart nothing is really uploading: those Shares go back in the queue (the key keeps a retry safe).</summary>
    public static int RequeueInterrupted()
    {
        using var conn = Database.Open();
        return RequeueInterrupted(conn);
    }

    internal static int RequeueInterrupted(SqliteConnection conn) =>
        conn.Exec("UPDATE community_shares SET status = 'Queued' WHERE status = 'Uploading'");

    /// <summary>The file is now the source of this Version. <paramref name="problem"/>: an Exhibit or Post Community refused.</summary>
    public static void MarkLive(FileId fileId, Guid workId, Guid versionId, string? problem = null)
    {
        using var conn = Database.Open();
        MarkLive(conn, fileId, workId, versionId, problem);
    }

    internal static void MarkLive(SqliteConnection conn, FileId fileId, Guid workId, Guid versionId, string? problem = null) =>
        conn.Exec("UPDATE community_shares SET status = 'Live', work_id = ?2, version_id = ?3, error = ?5, live_at = ?4 WHERE file_id = ?1",
            fileId, workId.ToString(), versionId.ToString(), Time.Now(), problem);

    /// <summary>A retryable failure puts the Share back in the queue; a final one leaves it Failed with the reason.</summary>
    public static void MarkFailed(FileId fileId, string error, bool retry)
    {
        using var conn = Database.Open();
        MarkFailed(conn, fileId, error, retry);
    }

    internal static void MarkFailed(SqliteConnection conn, FileId fileId, string error, bool retry) =>
        conn.Exec("UPDATE community_shares SET status = ?2, error = ?3 WHERE file_id = ?1",
            fileId, retry ? nameof(ShareStatus.Queued) : nameof(ShareStatus.Failed), error);

    /// <summary>
    /// Forgets a Share once its hosted Version is gone (or it never got there): the record goes, the file leaves the
    /// Community Collection, and its Community Tags are cleared. The file, its own tags and its edits are untouched.
    /// Returns whether there was one.
    /// </summary>
    public static bool Remove(FileId fileId)
    {
        using var conn = Database.Open();
        return Remove(conn, fileId);
    }

    internal static bool Remove(SqliteConnection conn, FileId fileId)
    {
        using var tx = conn.Tx();
        var removed = Forget(conn, fileId);
        CommunityTags.Prune(conn);
        tx.Commit();
        return removed;
    }

    static bool Forget(SqliteConnection conn, FileId fileId)
    {
        conn.Exec("""
            DELETE FROM acollections_files
            WHERE file_id = ?1 AND collection_id IN (SELECT id FROM acollections WHERE kind = ?2)
            """, fileId, CollectionKind);
        CommunityTags.Clear(conn, fileId);
        return conn.Exec("DELETE FROM community_shares WHERE file_id = ?1", fileId) > 0;
    }

    /// <summary>
    /// Reconciles Live Shares with what Community reports (<paramref name="works"/>, read at <paramref name="readAt"/>):
    /// updates each one's hosted state and Community Tags, and forgets Shares whose Work or Version was deleted on the
    /// web. Shares that went Live after the read are left for the next one. Local files are never touched.
    /// </summary>
    public static SyncOutcome ApplyHostedStatus(IReadOnlyList<HostedWork> works, DateTimeOffset readAt)
    {
        using var conn = Database.Open();
        return ApplyHostedStatus(conn, works, readAt);
    }

    internal static SyncOutcome ApplyHostedStatus(SqliteConnection conn, IReadOnlyList<HostedWork> works, DateTimeOffset readAt)
    {
        var byWork = works.ToDictionary(w => w.WorkId);
        int updated = 0, removed = 0;
        using var tx = conn.Tx();
        foreach (var share in All(conn).Where(s => s.Status == ShareStatus.Live && s.LiveAt < readAt))
        {
            if (share is not { WorkId: { } workId, VersionId: { } versionId }) continue;
            var work = byWork.GetValueOrDefault(workId);
            if (work?.Versions.FirstOrDefault(v => v.VersionId == versionId) is not { } version)
            {
                removed += Forget(conn, share.FileId) ? 1 : 0;
                continue;
            }
            updated += conn.Exec("""
                UPDATE community_shares SET hosted_exhibited = ?2, hosted_posts = ?3, hosted_critiques = ?4,
                    critiques_seen = MIN(critiques_seen, ?4)
                WHERE file_id = ?1 AND (hosted_exhibited != ?2 OR hosted_posts != ?3 OR hosted_critiques != ?4)
                """, share.FileId, work.Exhibited, version.Posts, version.Critiques);
            CommunityTags.Set(conn, share.FileId, CommunityTags.For(work.Exhibited, version));
        }
        CommunityTags.Prune(conn);
        tx.Commit();
        return new SyncOutcome(updated, removed);
    }

    /// <summary>The Member has seen the Critiques so far: none count as new until more arrive.</summary>
    public static int MarkCritiquesSeen()
    {
        using var conn = Database.Open();
        return MarkCritiquesSeen(conn);
    }

    internal static int MarkCritiquesSeen(SqliteConnection conn) =>
        conn.Exec("UPDATE community_shares SET critiques_seen = hosted_critiques WHERE critiques_seen != hosted_critiques");

    public static List<CommunityShare> All()
    {
        using var conn = Database.Open();
        return All(conn);
    }

    internal static List<CommunityShare> All(SqliteConnection conn) =>
        conn.Query($"SELECT {Columns} FROM community_shares ORDER BY queued_at, file_id", FromRow);

    internal static CommunityShare? Get(SqliteConnection conn, FileId fileId) =>
        conn.QueryRowOpt($"SELECT {Columns} FROM community_shares WHERE file_id = ?1", FromRow, fileId);

    /// <summary>The Community Collection's id, creating the collection the first time anything is Shared.</summary>
    internal static CollectionId EnsureCollection(SqliteConnection conn)
    {
        if (conn.QueryLongOpt("SELECT id FROM acollections WHERE kind = ?1", CollectionKind) is { } id)
            return new CollectionId(id);
        var now = Time.Now();
        long sortOrder = conn.QueryLong("SELECT COALESCE(MIN(sort_order), 1) - 1 FROM acollections");
        conn.Exec("INSERT INTO acollections (name, sort_order, created_at, updated_at, kind) VALUES (?1, ?2, ?3, ?3, ?4)",
            CollectionName, sortOrder, now, CollectionKind);
        return new CollectionId(conn.LastInsertRowId());
    }
}
