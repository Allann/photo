namespace Photo.Desktop.Services;

/// <summary>
/// Identifies the sidebar entry whose count should be written back once the content query
/// finishes (uiStore.requestCountUpdate in the original).
/// </summary>
public sealed record CountRequest(string Source, string Key);

/// <summary>
/// Selection hub between the left panels and the content view. Panels update
/// <see cref="LibrarySession"/> / <see cref="UiSettings"/> and call <see cref="Activate"/>; the content
/// view re-queries. After loading, the content publishes the count for <see cref="PendingCount"/>.
/// </summary>
public static class Nav
{
    /// <summary>The content source changed; argument = force a refresh even if nothing looks different.</summary>
    public static event Action<bool>? ContentChanged;

    /// <summary>A sidebar count became known (request, count).</summary>
    public static event Action<CountRequest, long>? CountAvailable;

    public static CountRequest? PendingCount { get; private set; }

    public static void Activate(CountRequest? count = null, bool force = false)
    {
        LibrarySession.Current.Save();
        PendingCount = count;
        ContentChanged?.Invoke(force);
    }

    public static void PublishCount(long count)
    {
        var request = PendingCount;
        if (request is null) return;
        PendingCount = null;
        CountAvailable?.Invoke(request, count);
    }

}
