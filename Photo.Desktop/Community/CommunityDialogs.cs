using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.Community;

/// <summary>The app's dialogs and toasts for <see cref="CommunityActions"/>.</summary>
public sealed class CommunityDialogs(Func<int, Task<bool>> confirmLargeBatch) : ICommunityPrompts
{
    static Loc L => Loc.Instance;

    public Task<bool> ConfirmSignInAsync() =>
        Dialogs.Confirm(L.Get("community.sign_in_first_title"), L.Get("community.sign_in_first_message"), L.Get("community.sign_in"));

    public Task<bool> ConfirmLargeBatchAsync(int count) => confirmLargeBatch(count);

    public Task<string?> AskShootingContextAsync() =>
        Dialogs.Prompt(L.Get("community.share_title"), "", L.Get("community.share_context_placeholder"), L.Get("community.share_ok"), multiLine: true);

    /// <summary>
    /// Keeps the established shooting-context prompt as the initial Share Plan UI. The plan already
    /// defaults every selected file to its appropriate new Work or Version target.
    /// </summary>
    public async Task<bool> ChooseShareAsync(SharePlan plan)
    {
        var context = await AskShootingContextAsync();
        if (context is null) return false;
        plan.ShootingContext = context;
        return true;
    }

    public Task<bool> ConfirmRemovalAsync(RemovalCost cost) =>
        Dialogs.Confirm(L.Get("community.remove_title"),
            L.T("community.remove_message", ("count", cost.Images), ("posts", cost.Posts), ("critiques", cost.Critiques)),
            L.Get("community.remove_ok"), warning: true);

    public Task<bool> ConfirmSeriesAsync(string name, int images) =>
        Dialogs.Confirm(L.Get("community.series_confirm_title"),
            L.T("community.series_confirm_message", ("count", images), ("name", name)), L.Get("community.series_confirm_ok"));

    public Task PaidTierOnlyAsync() =>
        Dialogs.Alert(L.Get("community.paid_tier_title"), L.Get("community.series_paid_tier_only"));

    public void Info(string key) => Toast.Info(L.Get(key));
    public void Success(string key, int count) => Toast.Success(L.T(key, ("count", count)));
    public void Problem(string message) => Toast.Error(L.T("community.problem", ("message", message)));
}

/// <summary>The one app-wide <see cref="IShareQueue"/>.</summary>
public static class AppShareQueue
{
    public static IShareQueue Instance { get; } = new ShareQueue.AppShareQueueAdapter();
}
