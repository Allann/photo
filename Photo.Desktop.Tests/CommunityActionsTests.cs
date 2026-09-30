using System.Net;
using System.Text.Json;
using Photo.Desktop.Community;

namespace Photo.Desktop.Tests;

public sealed class CommunityActionsTests
{
    sealed class Prompts : ICommunityPrompts
    {
        public bool SignIn = true, LargeBatch = true, Removal = true, Series = true;
        /// <summary>The Shooting Context the Member types in the Share dialog; null cancels the dialog.</summary>
        public string? Context = "Dawn";
        public SharePlan? ShownPlan;
        public RemovalCost? ShownCost;
        public readonly List<string> Said = [];
        public Task<bool> ConfirmSignInAsync() { Said.Add("asked to sign in"); return Task.FromResult(SignIn); }
        public Task<bool> ConfirmLargeBatchAsync(int count) => Task.FromResult(LargeBatch);
        public Task<bool> ChooseShareAsync(SharePlan plan)
        {
            ShownPlan = plan;
            plan.ShootingContext = Context;
            return Task.FromResult(Context is not null);
        }
        public Task<bool> ConfirmRemovalAsync(RemovalCost cost) { ShownCost = cost; return Task.FromResult(Removal); }
        public Task<bool> ConfirmSeriesAsync(string name, int images) => Task.FromResult(Series);
        public Task PaidTierOnlyAsync() { Said.Add("paid tier only"); return Task.CompletedTask; }
        public void Info(string key) => Said.Add(key);
        public void Success(string key, int count) => Said.Add($"{key} {count}");
        public void Problem(string message) => Said.Add($"problem: {message}");
    }

    sealed class Queue : IShareQueue
    {
        public int Queued = 2;
        public List<CommunityShare> Shared = [];
        public Exception? RemoveFails;
        public IReadOnlyCollection<ShareRequest>? Sent;
        public (string Name, IReadOnlyList<FileId> Ids)? SeriesSent;
        public IReadOnlyCollection<CommunityShare>? Removed;
        public IReadOnlyDictionary<FileId, CommunityShare> Statuses { get; } = new Dictionary<FileId, CommunityShare>();
        public string? LocalNameOf(Guid workId) => null;
        public Task<ShareOptions> ShareOptionsAsync() => Task.FromResult(new ShareOptions([], [], null));
        public Task<int> ShareAsync(IReadOnlyCollection<ShareRequest> requests)
        {
            Sent = requests;
            return Task.FromResult(Queued);
        }
        public Task<int> ShareSeriesAsync(string name, IReadOnlyList<FileId> orderedFileIds)
        {
            SeriesSent = (name, orderedFileIds);
            return Task.FromResult(orderedFileIds.Count);
        }
        public IReadOnlyList<CommunityShare> RemovableShares(IEnumerable<FileId> fileIds) => Shared.Where(s => fileIds.Contains(s.FileId)).ToList();
        public Task<RemovalCost> RemovalCostAsync(IReadOnlyCollection<CommunityShare> shares) => Task.FromResult(new RemovalCost(shares.Count, 1, 2, 0));
        public Task<int> RemoveAsync(IReadOnlyCollection<CommunityShare> shares)
        {
            if (RemoveFails is not null) throw RemoveFails;
            Removed = shares;
            return Task.FromResult(shares.Count);
        }
    }

    readonly Prompts _prompts = new();
    readonly Queue _queue = new();
    readonly MemoryCredentials _store = new();
    Action<string> _browser = FakeBrowser.Approving();
    static readonly FileId[] Two = [new(1), new(2)];
    static readonly (FileId Id, string Name)[] TwoImages = [(new(1), "a.jpg"), (new(2), "b.jpg")];

    CommunitySession NewSession() =>
        new(_store, new FakeCommunity().IssuesTokens().OnJson("/members/me", HttpStatusCode.OK, """{"alias":"A","tier":"Free"}"""),
            () => FakeCommunity.Endpoints, run => run(), _browser);

    CommunityActions Actions() => new(_prompts, NewSession(), _queue);

    void SignedIn() => _store.Secret = JsonSerializer.Serialize(new { Issuer = FakeCommunity.Endpoints.Issuer, RefreshToken = "rt" });

    static CommunityShare Share(long id) =>
        new(new FileId(id), Guid.NewGuid(), ShareStatus.Live, new ShareTarget.NewWork(null), false, [], Guid.NewGuid(), Guid.NewGuid(), null, 1,
            DateTimeOffset.UtcNow, null, HostedState.Unknown);

    /// <summary>Signed in from a stored session, as at app start.</summary>
    async Task<CommunityActions> SignedInActions()
    {
        SignedIn();
        var session = NewSession();
        await session.RestoreAsync();
        return new CommunityActions(_prompts, session, _queue);
    }

    [Fact]
    public async Task Sharing_signs_in_first_then_queues_the_images_with_the_Shooting_Context()
    {
        await Actions().ShareAsync(TwoImages);

        Assert.Equal(Two, _queue.Sent!.Select(r => r.FileId));
        Assert.All(_queue.Sent!, r => Assert.Equal(new ShareTarget.NewWork("Dawn"), r.Target));
        Assert.Equal(["asked to sign in", "community.share_queued_toast 2"], _prompts.Said);
    }

    [Fact]
    public async Task Declining_to_sign_in_or_a_failed_sign_in_shares_nothing()
    {
        _prompts.SignIn = false;
        await Actions().ShareAsync(TwoImages);
        Assert.Null(_queue.Sent);

        _prompts.SignIn = true;
        _browser = FakeBrowser.Denying();
        await Actions().ShareAsync(TwoImages);
        Assert.Null(_queue.Sent);
        Assert.Contains(_prompts.Said, s => s.StartsWith("problem: ") && s.Contains("Cancelled"));
    }

    [Fact]
    public async Task Nothing_is_shared_without_images_or_when_the_Member_cancels()
    {
        var actions = await SignedInActions();

        await actions.ShareAsync([]);
        _prompts.LargeBatch = false;
        await actions.ShareAsync(TwoImages);
        _prompts.LargeBatch = true;
        _prompts.Context = null;
        await actions.ShareAsync(TwoImages);

        Assert.Null(_queue.Sent);
        Assert.Equal(["community.share_images_only"], _prompts.Said);
    }

    [Fact]
    public async Task Sharing_files_already_shared_says_so()
    {
        _queue.Queued = 0;

        await (await SignedInActions()).ShareAsync(TwoImages);

        Assert.Equal(["community.share_nothing_new"], _prompts.Said);
    }

    [Fact]
    public async Task A_Series_is_a_Paid_Tier_feature()
    {
        await (await SignedInActions()).ShareSeriesAsync("Edges of the Day", Two);

        Assert.Null(_queue.SeriesSent);
        Assert.Equal(["paid tier only"], _prompts.Said);
    }

    [Fact]
    public async Task Removing_shows_the_cost_then_removes_the_shared_files_only()
    {
        _queue.Shared = [Share(1), Share(3)];

        await (await SignedInActions()).RemoveAsync(Two);

        Assert.Equal(new RemovalCost(1, 1, 2, 0), _prompts.ShownCost);
        Assert.Equal([1L], _queue.Removed!.Select(s => s.FileId.Value));
        Assert.Equal(["community.removed_toast 1"], _prompts.Said);
    }

    [Fact]
    public async Task Nothing_is_removed_when_nothing_is_shared_or_the_Member_changes_their_mind()
    {
        var actions = await SignedInActions();
        await actions.RemoveAsync(Two);
        Assert.Equal(["community.remove_nothing"], _prompts.Said);

        _queue.Shared = [Share(1)];
        _prompts.Removal = false;
        await actions.RemoveAsync(Two);
        Assert.Null(_queue.Removed);

        _prompts.SignIn = false;
        await Actions().RemoveAsync(Two);
        Assert.Null(_queue.Removed);
    }

    [Fact]
    public async Task A_Community_failure_while_removing_is_reported()
    {
        _queue.Shared = [Share(1)];
        _queue.RemoveFails = new HttpRequestException("Service unavailable");

        await (await SignedInActions()).RemoveAsync(Two);

        Assert.Equal(["problem: Service unavailable"], _prompts.Said);
    }
}
