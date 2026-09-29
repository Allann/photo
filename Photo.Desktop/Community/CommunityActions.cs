namespace Photo.Desktop.Community;

/// <summary>What the Share, Remove and Series flows ask of the Member and tell them (dialogs and toasts in the app).</summary>
public interface ICommunityPrompts
{
    Task<bool> ConfirmSignInAsync();
    Task<bool> ConfirmLargeBatchAsync(int count);
    /// <summary>The Share dialog: the Member fills in <paramref name="plan"/>; false when they cancel.</summary>
    Task<bool> ChooseShareAsync(SharePlan plan);
    Task<bool> ConfirmRemovalAsync(RemovalCost cost);
    Task<bool> ConfirmSeriesAsync(string name, int images);
    /// <summary>Tells a Free Tier Member the action is a Paid Tier feature.</summary>
    Task PaidTierOnlyAsync();
    void Info(string key);
    void Success(string key, int count);
    void Problem(string message);
}

/// <summary>The share queue as the flows use it (the app's <see cref="ShareQueue"/>, a fake in tests).</summary>
public interface IShareQueue
{
    IReadOnlyDictionary<FileId, CommunityShare> Statuses { get; }
    /// <summary>A local file name Shared as the Work, to label it for the Member.</summary>
    string? LocalNameOf(Guid workId);
    Task<ShareOptions> ShareOptionsAsync();
    Task<int> ShareAsync(IReadOnlyCollection<ShareRequest> requests);
    Task<int> ShareSeriesAsync(string name, IReadOnlyList<FileId> orderedFileIds);
    IReadOnlyList<CommunityShare> RemovableShares(IEnumerable<FileId> fileIds);
    Task<RemovalCost> RemovalCostAsync(IReadOnlyCollection<CommunityShare> shares);
    Task<int> RemoveAsync(IReadOnlyCollection<CommunityShare> shares);
}

/// <summary>
/// "Share to Community…", "Remove from Community…" and "Share collection as Series…" (ADR-0009). Each signs in first
/// when needed; none ever changes a local file.
/// </summary>
public sealed class CommunityActions(ICommunityPrompts prompts, CommunitySession session, IShareQueue queue)
{
    /// <summary>Offers to sign in when needed; true once the Member is signed in.</summary>
    public async Task<bool> EnsureSignedInAsync()
    {
        if (session.IsSignedIn) return true;
        if (!await prompts.ConfirmSignInAsync()) return false;
        await session.SignInAsync();
        if (!session.IsSignedIn && session.Problem is { } problem) prompts.Problem(problem);
        return session.IsSignedIn;
    }

    /// <summary>Opens the Share dialog for the chosen images and queues what the Member chose.</summary>
    public async Task ShareAsync(IReadOnlyList<(FileId Id, string Name)> images)
    {
        if (images.Count == 0)
        {
            prompts.Info("community.share_images_only");
            return;
        }
        if (!await EnsureSignedInAsync() || !await prompts.ConfirmLargeBatchAsync(images.Count)) return;

        await GuardAsync(async () =>
        {
            var plan = new SharePlan(images, queue.Statuses, await queue.ShareOptionsAsync(), queue.LocalNameOf);
            if (!await prompts.ChooseShareAsync(plan) || !plan.CanShare) return;

            var queued = await queue.ShareAsync(plan.Requests());
            if (queued > 0) prompts.Success("community.share_queued_toast", queued);
            else prompts.Info("community.share_nothing_new");
        });
    }

    /// <summary>After confirming what goes with them, deletes the chosen files' hosted Versions and forgets their Shares.</summary>
    public async Task RemoveAsync(IReadOnlyCollection<FileId> fileIds)
    {
        var shares = queue.RemovableShares(fileIds);
        if (shares.Count == 0)
        {
            prompts.Info("community.remove_nothing");
            return;
        }
        if (!await EnsureSignedInAsync()) return;

        await GuardAsync(async () =>
        {
            if (!await prompts.ConfirmRemovalAsync(await queue.RemovalCostAsync(shares))) return;
            prompts.Success("community.removed_toast", await queue.RemoveAsync(shares));
        });
    }

    /// <summary>
    /// Paid Tier: Shares the collection's images not yet in Community, Exhibits them all, and makes a Series in the
    /// collection's order. A one-off: later changes to the collection do not change the Series.
    /// </summary>
    public async Task ShareSeriesAsync(string name, IReadOnlyList<FileId> orderedImageIds)
    {
        if (orderedImageIds.Count == 0)
        {
            prompts.Info("community.series_images_only");
            return;
        }
        if (!await EnsureSignedInAsync()) return;
        if (session.Profile is null) await session.RefreshProfileAsync();
        if (session.Profile is not { } profile)
        {
            prompts.Problem(session.Problem ?? "Community is unreachable.");
            return;
        }
        if (!profile.IsPaidTier)
        {
            await prompts.PaidTierOnlyAsync();
            return;
        }
        if (!await prompts.ConfirmSeriesAsync(name, orderedImageIds.Count)) return;

        await GuardAsync(async () =>
        {
            await queue.ShareSeriesAsync(name, orderedImageIds);
            prompts.Success("community.series_queued_toast", orderedImageIds.Count);
        });
    }

    async Task GuardAsync(Func<Task> action)
    {
        try { await action(); }
        catch (Exception e) when (e is HttpRequestException or NotSignedInException or TaskCanceledException)
        {
            prompts.Problem(e.Message);
        }
    }
}
