using System.Text.Json.Nodes;
using Photo.Library.Core;
using Photo.Library.Data;
using Microsoft.Data.Sqlite;

namespace Photo.Library.Tests;

/// <summary>Status read-back (ADR-0009) and the protected Community Tags it maintains.</summary>
public sealed class CommunitySyncTests : IDisposable
{
    readonly SqliteConnection _conn = TestCatalog.Open();

    public void Dispose() => _conn.Dispose();

    static readonly FileId A = new(1), B = new(2);
    static readonly Guid Coastal = Guid.NewGuid(), Night = Guid.NewGuid();
    static readonly DateTimeOffset Later = DateTimeOffset.UtcNow.AddMinutes(1);

    (Guid Work, Guid Version) Live(FileId file)
    {
        CommunityShares.Queue(_conn, [file], null);
        var ids = (Guid.NewGuid(), Guid.NewGuid());
        CommunityShares.MarkLive(_conn, file, ids.Item1, ids.Item2);
        _conn.Exec("UPDATE community_shares SET live_at = live_at - 60 WHERE file_id = ?1", file);
        return ids;
    }

    static HostedWork Work(Guid work, Guid version, bool exhibited = false, int posts = 0, int critiques = 0, params HostedGroup[] groups) =>
        new(work, exhibited, [new HostedVersion(version, posts, critiques, groups)]);

    List<string> TagsOf(FileId file) => _conn.Query("""
        SELECT t.name FROM afile_tags ft JOIN atags t ON t.id = ft.tag_id WHERE ft.file_id = ?1 ORDER BY t.name
        """, r => r.S(0), file);

    CommunityShare ShareOf(FileId file) => CommunityShares.All(_conn).Single(s => s.FileId == file);

    long CommunityGroupId() => _conn.QueryLong("SELECT id FROM atag_groups WHERE kind = 'community'");

    [Fact]
    public void Sync_records_the_hosted_status_and_tags_the_file()
    {
        var (work, version) = Live(A);

        CommunityShares.ApplyHostedStatus(_conn, [Work(work, version, exhibited: true, posts: 2, critiques: 3, new HostedGroup(Coastal, "Coastal Light"))], Later);

        Assert.Equal(new HostedState(true, 2, 3, 0), ShareOf(A).Hosted);
        Assert.Equal(3, ShareOf(A).Hosted.NewCritiques);
        Assert.Equal(["Coastal Light", "Critiqued", "Exhibited"], TagsOf(A));
        Assert.Equal(1, _conn.QueryLong("SELECT has_tags FROM afiles WHERE id = 1"));
        Assert.Equal(3, _conn.QueryLong("SELECT COUNT(*) FROM atags WHERE group_id = ?1", CommunityGroupId()));
    }

    [Fact]
    public void A_Group_rename_renames_its_tag_and_leaving_the_Group_drops_it()
    {
        var (work, version) = Live(A);
        CommunityShares.ApplyHostedStatus(_conn, [Work(work, version, groups: new HostedGroup(Coastal, "Coastal Light"))], Later);

        CommunityShares.ApplyHostedStatus(_conn, [Work(work, version, groups: new HostedGroup(Coastal, "Coast & Sea"))], Later);
        Assert.Equal(["Coast & Sea"], TagsOf(A));

        CommunityShares.ApplyHostedStatus(_conn, [Work(work, version)], Later);
        Assert.Empty(TagsOf(A));
        Assert.Equal(0, _conn.QueryLong("SELECT COUNT(*) FROM atags"));
        Assert.Equal(0, _conn.QueryLong("SELECT has_tags FROM afiles WHERE id = 1"));
    }

    [Fact]
    public void Works_or_Versions_deleted_on_the_web_leave_the_collection_and_their_tags_go()
    {
        var (workA, versionA) = Live(A);
        var (workB, _) = Live(B);
        CommunityShares.ApplyHostedStatus(_conn, [Work(workA, versionA, exhibited: true), Work(workB, ShareOf(B).VersionId!.Value, exhibited: true)], Later);

        // A's Work is gone; B's Work is there but not the Version B was Shared as.
        var outcome = CommunityShares.ApplyHostedStatus(_conn, [Work(workB, Guid.NewGuid())], Later);

        Assert.Equal(2, outcome.Removed);
        Assert.Empty(CommunityShares.All(_conn));
        Assert.Empty(TagsOf(A));
        Assert.Empty(TagsOf(B));
        Assert.Equal(0, _conn.QueryLong("SELECT COUNT(*) FROM acollections_files"));
        Assert.Equal(3, _conn.QueryLong("SELECT COUNT(*) FROM afiles"));
    }

    [Fact]
    public void A_Share_that_went_Live_after_the_read_is_left_for_the_next_one()
    {
        CommunityShares.Queue(_conn, [A], null);
        CommunityShares.MarkLive(_conn, A, Guid.NewGuid(), Guid.NewGuid());

        var outcome = CommunityShares.ApplyHostedStatus(_conn, [], Time.Now().AddSeconds(-5));

        Assert.Equal(new SyncOutcome(0, 0), outcome);
        Assert.Single(CommunityShares.All(_conn));
    }

    [Fact]
    public void Shares_not_yet_Live_are_not_reconciled()
    {
        CommunityShares.Queue(_conn, [A], null);

        CommunityShares.ApplyHostedStatus(_conn, [], Later);

        Assert.Equal(ShareStatus.Queued, ShareOf(A).Status);
    }

    [Fact]
    public void Seen_Critiques_stop_counting_as_new_until_more_arrive()
    {
        var (work, version) = Live(A);
        CommunityShares.ApplyHostedStatus(_conn, [Work(work, version, critiques: 2)], Later);

        CommunityShares.MarkCritiquesSeen(_conn);
        Assert.Equal(0, ShareOf(A).Hosted.NewCritiques);

        CommunityShares.ApplyHostedStatus(_conn, [Work(work, version, critiques: 5)], Later);
        Assert.Equal(3, ShareOf(A).Hosted.NewCritiques);
    }

    [Fact]
    public void Removing_from_Community_clears_Community_Tags_but_keeps_the_Members_own()
    {
        var (work, version) = Live(A);
        _conn.Exec("INSERT INTO atags (name, group_id) VALUES ('Keeper', 1)");
        _conn.Exec("INSERT INTO afile_tags (file_id, tag_id) SELECT 1, id FROM atags WHERE name = 'Keeper'");
        CommunityShares.ApplyHostedStatus(_conn, [Work(work, version, exhibited: true)], Later);

        CommunityShares.Remove(_conn, A);

        Assert.Equal(["Keeper"], TagsOf(A));
    }

    [Fact]
    public void A_Members_tag_with_the_same_name_keeps_its_name()
    {
        _conn.Exec("INSERT INTO atags (name, group_id) VALUES ('Exhibited', 1)");
        var (work, version) = Live(A);

        CommunityShares.ApplyHostedStatus(_conn, [Work(work, version, exhibited: true)], Later);
        CommunityShares.ApplyHostedStatus(_conn, [Work(work, version, exhibited: true)], Later);

        Assert.Equal(["Exhibited (Community)"], TagsOf(A));
        Assert.Equal(1, _conn.QueryLong("SELECT COUNT(*) FROM atags WHERE name = 'Exhibited'"));
    }

    [Fact]
    public void The_Community_group_and_its_tags_are_recognised_as_protected()
    {
        var (work, version) = Live(A);
        CommunityShares.ApplyHostedStatus(_conn, [Work(work, version, exhibited: true)], Later);
        var tag = new TagId(_conn.QueryLong("SELECT tag_id FROM community_tags"));

        Assert.True(CommunityTags.IsProtectedGroup(_conn, new TagGroupId(CommunityGroupId())));
        Assert.True(CommunityTags.IsProtectedTag(_conn, tag));
        Assert.False(CommunityTags.IsProtectedGroup(_conn, new TagGroupId(1)));
        Assert.Throws<PhotoLibraryException>(() => CommunityTags.EnsureEditableTag(_conn, tag));
        Assert.Throws<PhotoLibraryException>(() => CommunityTags.EnsureEditableGroup(_conn, new TagGroupId(CommunityGroupId())));
    }

    [Fact]
    public void A_smart_album_tag_rule_finds_files_by_Community_Tag()
    {
        var (work, version) = Live(A);
        Live(B);
        CommunityShares.ApplyHostedStatus(_conn, [Work(work, version, exhibited: true)], Later);
        var exhibited = _conn.QueryLong("SELECT tag_id FROM community_tags WHERE key = 'exhibited'");

        var args = new List<object?>();
        var condition = AFile.BuildSmartRuleCondition(new SmartRule { Field = "tag", Operator = "has", Value = JsonValue.Create(exhibited) }, args);
        var matches = _conn.Query($"SELECT a.id FROM afiles a WHERE {condition}", r => r.L(0), [.. args]);

        Assert.Equal([1L], matches);
    }
}

/// <summary>"Share collection as Series…": a one-off snapshot that reuses files already in Community.</summary>
public sealed class CommunitySeriesTests : IDisposable
{
    readonly SqliteConnection _conn = TestCatalog.Open();

    public void Dispose() => _conn.Dispose();

    static readonly FileId A = new(1), B = new(2), C = new(3);

    Dictionary<FileId, CommunityShare> Shares() => CommunityShares.All(_conn).ToDictionary(s => s.FileId);

    [Fact]
    public void Requesting_a_Series_shares_and_Exhibits_only_files_not_yet_in_Community()
    {
        CommunityShares.Queue(_conn, [B], null);
        CommunityShares.MarkLive(_conn, B, Guid.NewGuid(), Guid.NewGuid());

        var (request, queued) = CommunitySeries.Request(_conn, " Tidal ", [C, B, A]);

        Assert.Equal([C, A], queued);
        Assert.Equal("Tidal", request.Name);
        Assert.Equal([C, B, A], request.FileIds);
        var shares = Shares();
        Assert.True(shares[C].Exhibit);
        Assert.True(shares[A].Exhibit);
        Assert.Equal(ShareStatus.Live, shares[B].Status);
        Assert.Single(CommunitySeries.Pending(_conn));
    }

    [Fact]
    public void A_Series_waits_for_uploads_then_lists_Works_in_the_collections_order()
    {
        var (request, _) = CommunitySeries.Request(_conn, "Tidal", [C, A, B]);
        Assert.IsType<SeriesReadiness.Waiting>(CommunitySeries.Readiness(request, Shares()));

        var works = new Dictionary<FileId, Guid> { [A] = Guid.NewGuid(), [B] = Guid.NewGuid(), [C] = Guid.NewGuid() };
        foreach (var (file, work) in works) CommunityShares.MarkLive(_conn, file, work, Guid.NewGuid());

        var ready = Assert.IsType<SeriesReadiness.Ready>(CommunitySeries.Readiness(request, Shares()));
        Assert.Equal([works[C], works[A], works[B]], ready.WorkIds);
    }

    [Fact]
    public void Later_changes_to_the_collection_do_not_change_the_request()
    {
        var (request, _) = CommunitySeries.Request(_conn, "Tidal", [A, B]);
        _conn.Exec("INSERT INTO acollections (name, created_at, updated_at) VALUES ('Tidal', 0, 0)");

        CommunitySeries.Request(_conn, "Other", [C]);

        Assert.Equal([A, B], CommunitySeries.Pending(_conn).Single(r => r.Id == request.Id).FileIds);
    }

    [Fact]
    public void A_file_that_could_not_be_shared_blocks_the_Series()
    {
        var (request, _) = CommunitySeries.Request(_conn, "Tidal", [A, B]);
        CommunityShares.MarkLive(_conn, A, Guid.NewGuid(), Guid.NewGuid());
        CommunityShares.MarkFailed(_conn, B, "refused", retry: false);

        Assert.Equal(new SeriesReadiness.Blocked(1), CommunitySeries.Readiness(request, Shares()));
    }
}
