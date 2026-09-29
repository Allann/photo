using Photo.Library.Core;
using Photo.Library.Data;
using Microsoft.Data.Sqlite;

namespace Photo.Library.Tests;

/// <summary>A throwaway in-memory catalog with the tables Community sharing touches, at the real schema steps.</summary>
static class TestCatalog
{
    public static SqliteConnection Open()
    {
        var conn = new SqliteConnection("Data Source=:memory:");
        conn.Open();
        conn.ExecBatch("""
            PRAGMA foreign_keys = ON;
            CREATE TABLE afiles (id INTEGER PRIMARY KEY, has_tags INTEGER);
            CREATE TABLE acollections (id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL, sort_order INTEGER NOT NULL DEFAULT 0,
                created_at INTEGER NOT NULL, updated_at INTEGER NOT NULL, kind TEXT);
            CREATE TABLE acollections_files (collection_id INTEGER NOT NULL, file_id INTEGER NOT NULL, added_at INTEGER NOT NULL,
                PRIMARY KEY (collection_id, file_id));
            CREATE TABLE atag_groups (id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL, is_default INTEGER NOT NULL DEFAULT 0,
                sort_order INTEGER NOT NULL DEFAULT 0);
            INSERT INTO atag_groups (name, is_default) VALUES ('Default', 1);
            CREATE TABLE atags (id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL UNIQUE, group_id INTEGER REFERENCES atag_groups(id));
            CREATE TABLE afile_tags (file_id INTEGER NOT NULL, tag_id INTEGER NOT NULL, PRIMARY KEY (file_id, tag_id),
                FOREIGN KEY (file_id) REFERENCES afiles(id) ON DELETE CASCADE, FOREIGN KEY (tag_id) REFERENCES atags(id) ON DELETE CASCADE);
            INSERT INTO afiles (id) VALUES (1), (2), (3);
            """);
        conn.ExecBatch(CommunityShares.SchemaSql);
        CommunityShares.Migrate21(conn);
        return conn;
    }
}

/// <summary>Share records against the real schema step, on a throwaway in-memory catalog.</summary>
public sealed class CommunitySharesTests : IDisposable
{
    readonly SqliteConnection _conn = TestCatalog.Open();

    public void Dispose() => _conn.Dispose();

    static readonly FileId A = new(1), B = new(2);

    List<long> CollectionFiles() => _conn.Query("""
        SELECT cf.file_id FROM acollections_files cf JOIN acollections c ON c.id = cf.collection_id
        WHERE c.kind = 'community' ORDER BY cf.file_id
        """, r => r.L(0));

    [Fact]
    public void Queue_creates_one_record_per_file_and_fills_the_Community_Collection()
    {
        var queued = CommunityShares.Queue(_conn, [A, B, A], "Dawn");

        Assert.Equal([A, B], queued);
        Assert.Equal([1L, 2L], CollectionFiles());
        var shares = CommunityShares.All(_conn);
        Assert.All(shares, s => Assert.Equal(ShareStatus.Queued, s.Status));
        Assert.All(shares, s => Assert.Equal(new ShareTarget.NewWork("Dawn"), s.Target));
        Assert.NotEqual(shares[0].ShareKey, shares[1].ShareKey);
        Assert.Equal(1, _conn.QueryLong("SELECT COUNT(*) FROM acollections WHERE kind = 'community'"));
    }

    [Fact]
    public void A_file_on_its_way_is_not_queued_twice()
    {
        CommunityShares.Queue(_conn, [A], null);
        var key = CommunityShares.All(_conn).Single().ShareKey;
        CommunityShares.TakeNext(_conn);

        Assert.Empty(CommunityShares.Queue(_conn, [A], "again"));
        Assert.Equal(key, CommunityShares.All(_conn).Single().ShareKey);
    }

    [Fact]
    public void The_dialog_choices_are_kept_with_the_Share()
    {
        var work = Guid.NewGuid();
        var group = Guid.NewGuid();

        CommunityShares.Queue(_conn, [
            new ShareRequest(A, new ShareTarget.NewVersion(work, "  lifted shadows "), Exhibit: true, [new GroupPost(group, true, false)]),
            new ShareRequest(B, new ShareTarget.NewWork("  "), Exhibit: false),
        ]);

        var shares = CommunityShares.All(_conn).ToDictionary(s => s.FileId);
        Assert.Equal(new ShareTarget.NewVersion(work, "lifted shadows"), shares[A].Target);
        Assert.True(shares[A].Exhibit);
        Assert.Equal([new GroupPost(group, true, false)], shares[A].Posts);
        Assert.Equal(new ShareTarget.NewWork(null), shares[B].Target);
        Assert.False(shares[B].Exhibit);
        Assert.Empty(shares[B].Posts);
    }

    [Fact]
    public void Sharing_a_Live_file_again_as_a_new_Version_uses_a_new_key_and_keeps_the_hosted_Version_until_it_is_Live()
    {
        CommunityShares.Queue(_conn, [A], null);
        var first = CommunityShares.All(_conn).Single();
        var (work, version) = (Guid.NewGuid(), Guid.NewGuid());
        CommunityShares.MarkLive(_conn, A, work, version);

        var again = CommunityShares.Queue(_conn, [new ShareRequest(A, new ShareTarget.NewVersion(work, "re-edit"))]);

        Assert.Equal([A], again);
        var share = CommunityShares.All(_conn).Single();
        Assert.NotEqual(first.ShareKey, share.ShareKey);
        Assert.Equal(ShareStatus.Queued, share.Status);
        Assert.Equal((work, version), (share.WorkId, share.VersionId));
        Assert.Equal(new ShareTarget.NewVersion(work, "re-edit"), share.Target);
    }

    [Fact]
    public void Retrying_failed_Shares_keeps_their_keys_and_choices()
    {
        var group = Guid.NewGuid();
        CommunityShares.Queue(_conn, [new ShareRequest(A, new ShareTarget.NewWork("Dawn"), true, [new GroupPost(group, false, true)])]);
        var taken = CommunityShares.TakeNext(_conn)!;
        CommunityShares.MarkFailed(_conn, A, "refused", retry: false);

        Assert.Equal(1, CommunityShares.RetryFailed(_conn));

        var share = CommunityShares.All(_conn).Single();
        Assert.Equal((ShareStatus.Queued, taken.ShareKey, 0), (share.Status, share.ShareKey, share.Attempts));
        Assert.Equal(new ShareTarget.NewWork("Dawn"), share.Target);
        Assert.True(share.Exhibit);
        Assert.Single(share.Posts);
    }

    [Fact]
    public void A_follow_through_problem_leaves_the_Share_Live_with_the_reason()
    {
        CommunityShares.Queue(_conn, [A], null);

        CommunityShares.MarkLive(_conn, A, Guid.NewGuid(), Guid.NewGuid(), "Free Tier Members may Exhibit up to 10 Works.");

        var share = CommunityShares.All(_conn).Single();
        Assert.Equal(ShareStatus.Live, share.Status);
        Assert.Equal("Free Tier Members may Exhibit up to 10 Works.", share.Error);
    }

    [Fact]
    public void A_failed_share_is_queued_again_with_the_same_key_so_the_retry_cannot_duplicate_the_Work()
    {
        CommunityShares.Queue(_conn, [A], null);
        var taken = CommunityShares.TakeNext(_conn)!;
        CommunityShares.MarkFailed(_conn, A, "Community rejected the image", retry: false);

        var requeued = CommunityShares.Queue(_conn, [A], null);

        Assert.Equal([A], requeued);
        var share = CommunityShares.All(_conn).Single();
        Assert.Equal(taken.ShareKey, share.ShareKey);
        Assert.Equal(ShareStatus.Queued, share.Status);
        Assert.Null(share.Error);
    }

    [Fact]
    public void TakeNext_hands_out_each_queued_share_once_and_counts_attempts()
    {
        CommunityShares.Queue(_conn, [A, B], null);

        var first = CommunityShares.TakeNext(_conn)!;
        var second = CommunityShares.TakeNext(_conn)!;

        Assert.NotEqual(first.FileId, second.FileId);
        Assert.Null(CommunityShares.TakeNext(_conn));
        Assert.Equal(ShareStatus.Uploading, first.Status);
        Assert.Equal(1, first.Attempts);
    }

    [Fact]
    public void Retryable_failures_and_interrupted_uploads_return_to_the_queue()
    {
        CommunityShares.Queue(_conn, [A, B], null);
        var a = CommunityShares.TakeNext(_conn)!;
        CommunityShares.TakeNext(_conn);
        CommunityShares.MarkFailed(_conn, a.FileId, "timeout", retry: true);

        Assert.Equal(1, CommunityShares.RequeueInterrupted(_conn));
        Assert.All(CommunityShares.All(_conn), s => Assert.Equal(ShareStatus.Queued, s.Status));
    }

    [Fact]
    public void Live_records_the_hosted_Work_and_Version()
    {
        CommunityShares.Queue(_conn, [A], null);
        var work = Guid.NewGuid();
        var version = Guid.NewGuid();

        CommunityShares.MarkLive(_conn, A, work, version);

        var share = CommunityShares.All(_conn).Single();
        Assert.Equal((ShareStatus.Live, work, version), (share.Status, share.WorkId, share.VersionId));
        Assert.NotNull(share.LiveAt);
    }

    [Fact]
    public void Unknown_files_are_not_queued()
    {
        Assert.Empty(CommunityShares.Queue(_conn, [new FileId(99)], null));
        Assert.Empty(CommunityShares.All(_conn));
    }

    [Fact]
    public void Remove_forgets_the_Share_and_takes_the_file_out_of_the_Community_Collection_only()
    {
        CommunityShares.Queue(_conn, [A, B], null);
        _conn.Exec("INSERT INTO acollections (name, created_at, updated_at) VALUES ('Mine', 0, 0)");
        _conn.Exec("INSERT INTO acollections_files (collection_id, file_id, added_at) SELECT id, 1, 0 FROM acollections WHERE name = 'Mine'");

        Assert.True(CommunityShares.Remove(_conn, A));
        Assert.False(CommunityShares.Remove(_conn, A));

        Assert.Equal([B], CommunityShares.All(_conn).Select(s => s.FileId));
        Assert.Equal([2L], CollectionFiles());
        Assert.Equal(1, _conn.QueryLong("SELECT COUNT(*) FROM acollections_files WHERE file_id = 1"));
        Assert.Equal(1, _conn.QueryLong("SELECT COUNT(*) FROM afiles WHERE id = 1"));
    }

    [Fact]
    public void A_removed_file_can_be_Shared_again_as_a_new_Work()
    {
        CommunityShares.Queue(_conn, [A], null);
        var first = CommunityShares.All(_conn).Single().ShareKey;
        CommunityShares.Remove(_conn, A);

        CommunityShares.Queue(_conn, [A], null);

        Assert.NotEqual(first, CommunityShares.All(_conn).Single().ShareKey);
    }
}
