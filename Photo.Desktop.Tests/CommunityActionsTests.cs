using System.Net;
using System.Text.Json;
using Photo.Desktop.Community;

namespace Photo.Desktop.Tests;

public sealed class CommunityActionsTests
{
    sealed class Prompts : ICommunityPrompts
    {
        public bool SignIn = true, LargeBatch = true, Removal = true;
        public string? Context = "Dawn";
        public RemovalCost? ShownCost;
        public readonly List<string> Said = [];
        public Task<bool> ConfirmSignInAsync() { Said.Add("asked to sign in"); return Task.FromResult(SignIn); }
        public Task<bool> ConfirmLargeBatchAsync(int count) => Task.FromResult(LargeBatch);
        public Task<string?> AskShootingContextAsync() => Task.FromResult(Context);
        public Task<bool> ConfirmRemovalAsync(RemovalCost cost) { ShownCost = cost; return Task.FromResult(Removal); }
        public void Info(string key) => Said.Add(key);
        public void Success(string key, int count) => Said.Add($"{key} {count}");
        public void Problem(string message) => Said.Add($"problem: {message}");
    }

    sealed class Queue : IShareQueue
    {
        public int Queued = 2;
        public List<CommunityShare> Shared = [];
        public Exception? RemoveFails;
        public (IReadOnlyCollection<FileId> Ids, string? Context)? Sent;
        public IReadOnlyCollection<CommunityShare>? Removed;
        public Task<int> ShareAsync(IReadOnlyCollection<FileId> fileIds, string? shootingContext)
        {
            Sent = (fileIds, shootingContext);
            return Task.FromResult(Queued);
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

    CommunitySession NewSession() =>
        new(_store, new FakeCommunity().IssuesTokens().OnJson("/members/me", HttpStatusCode.OK, """{"alias":"A","tier":"Free"}"""),
            () => FakeCommunity.Endpoints, run => run(), _browser);

    CommunityActions Actions() => new(_prompts, NewSession(), _queue);

    void SignedIn() => _store.Secret = JsonSerializer.Serialize(new { Issuer = FakeCommunity.Endpoints.Issuer, RefreshToken = "rt" });

    static CommunityShare Share(long id) =>
        new(new FileId(id), Guid.NewGuid(), ShareStatus.Live, null, Guid.NewGuid(), Guid.NewGuid(), null, 1, DateTimeOffset.UtcNow, null);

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
        await Actions().ShareAsync(Two);

        Assert.Equal(Two, _queue.Sent!.Value.Ids);
        Assert.Equal("Dawn", _queue.Sent.Value.Context);
        Assert.Equal(["asked to sign in", "community.share_queued_toast 2"], _prompts.Said);
    }

    [Fact]
    public async Task Declining_to_sign_in_or_a_failed_sign_in_shares_nothing()
    {
        _prompts.SignIn = false;
        await Actions().ShareAsync(Two);
        Assert.Null(_queue.Sent);

        _prompts.SignIn = true;
        _browser = FakeBrowser.Denying();
        await Actions().ShareAsync(Two);
        Assert.Null(_queue.Sent);
        Assert.Contains(_prompts.Said, s => s.StartsWith("problem: ") && s.Contains("Cancelled"));
    }

    [Fact]
    public async Task Nothing_is_shared_without_images_or_when_the_Member_cancels()
    {
        var actions = await SignedInActions();

        await actions.ShareAsync([]);
        _prompts.LargeBatch = false;
        await actions.ShareAsync(Two);
        _prompts.LargeBatch = true;
        _prompts.Context = null;
        await actions.ShareAsync(Two);

        Assert.Null(_queue.Sent);
        Assert.Equal(["community.share_images_only"], _prompts.Said);
    }

    [Fact]
    public async Task Sharing_files_already_shared_says_so()
    {
        _queue.Queued = 0;

        await (await SignedInActions()).ShareAsync(Two);

        Assert.Equal(["community.share_nothing_new"], _prompts.Said);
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
