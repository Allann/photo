using System.Net;
using System.Text.Json;
using Photo.Desktop.Community;

namespace Photo.Desktop.Tests;

public sealed class ShareRemovalTests
{
    sealed class Records : IShareRecords
    {
        public readonly List<long> Removed = [];
        public CommunityShare? TakeNext() => null;
        public void MarkLive(FileId fileId, Guid workId, Guid versionId, string? problem) { }
        public void MarkFailed(FileId fileId, string error, bool retry) { }
        public void Remove(FileId fileId) => Removed.Add(fileId.Value);
    }

    readonly FakeCommunity _community = new FakeCommunity().IssuesTokens();
    readonly Records _records = new();

    ShareRemoval Removal()
    {
        var store = new MemoryCredentials { Secret = JsonSerializer.Serialize(new { Issuer = FakeCommunity.Endpoints.Issuer, RefreshToken = "rt" }) };
        var session = new CommunitySession(store, _community, () => FakeCommunity.Endpoints, run => run());
        return new ShareRemoval(_records, new ShareRemover(session));
    }

    static CommunityShare Share(long id, ShareStatus status = ShareStatus.Live, bool hosted = true) =>
        new(new FileId(id), Guid.NewGuid(), status, new ShareTarget.NewWork(null), false, [], hosted ? Guid.NewGuid() : null,
            hosted ? Guid.NewGuid() : null, null, 1, DateTimeOffset.UtcNow, null, HostedState.Unknown);

    static string VersionPath(CommunityShare s) => $"/works/{s.WorkId}/versions/{s.VersionId}";

    [Fact]
    public async Task The_cost_adds_up_Posts_Critiques_and_Works_Community_would_delete()
    {
        var (a, b) = (Share(1), Share(2));
        _community.OnJson(VersionPath(a) + "/deletion-cost", HttpStatusCode.OK, """{"posts":2,"critiques":3,"deletesWork":true}""");
        _community.OnJson(VersionPath(b) + "/deletion-cost", HttpStatusCode.OK, """{"posts":1,"critiques":0,"deletesWork":false}""");

        var cost = await Removal().CostAsync([a, b, Share(3, ShareStatus.Failed, hosted: false)], CancellationToken.None);

        Assert.Equal(new RemovalCost(Images: 3, Posts: 3, Critiques: 3, WorksDeleted: 1), cost);
    }

    [Fact]
    public async Task A_Version_Community_no_longer_has_costs_nothing_and_is_simply_forgotten()
    {
        var gone = Share(1);
        _community.On(VersionPath(gone) + "/deletion-cost", (_, _) => new HttpResponseMessage(HttpStatusCode.NotFound));
        _community.On(VersionPath(gone), (_, _) => new HttpResponseMessage(HttpStatusCode.NotFound));

        var cost = await Removal().CostAsync([gone], CancellationToken.None);
        var removed = await Removal().RemoveAsync([gone], CancellationToken.None);

        Assert.Equal(RemovalCost.None with { Images = 1 }, cost);
        Assert.Equal(1, removed);
        Assert.Equal([1L], _records.Removed);
    }

    [Fact]
    public async Task Removing_deletes_the_hosted_Version_then_the_share_record()
    {
        var live = Share(1);
        _community.On(VersionPath(live), (_, _) => new HttpResponseMessage(HttpStatusCode.NoContent));

        await Removal().RemoveAsync([live, Share(2, ShareStatus.Queued, hosted: false)], CancellationToken.None);

        var delete = Assert.Single(_community.Requests, r => r.Request.Method == HttpMethod.Delete);
        Assert.Equal($"http://api.test{VersionPath(live)}", delete.Request.RequestUri!.ToString());
        Assert.Equal([1L, 2L], _records.Removed);
    }

    [Fact]
    public async Task When_Community_refuses_the_local_record_is_kept()
    {
        var live = Share(1);
        _community.On(VersionPath(live), (_, _) => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        await Assert.ThrowsAsync<HttpRequestException>(() => Removal().RemoveAsync([live], CancellationToken.None));

        Assert.Empty(_records.Removed);
    }

    [Fact]
    public void Shares_still_uploading_are_left_alone()
    {
        var removable = ShareRemoval.Removable([Share(1), Share(2, ShareStatus.Uploading), Share(3, ShareStatus.Failed)]);

        Assert.Equal([1L, 3L], removable.Select(s => s.FileId.Value));
    }
}
