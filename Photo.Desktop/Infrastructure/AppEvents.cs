using Avalonia.Threading;

namespace Photo.Desktop.Infrastructure;

/// <summary>
/// UI-thread event hub. Backend notifications (<see cref="Events"/>) are re-posted to the UI thread
/// and UI components publish their own cross-panel messages ("albums-refreshed", "library-switched"…)
/// through the same names the Vue frontend used.
/// </summary>
public static class AppEvents
{
    static readonly Dictionary<string, List<Action<object?>>> Handlers = new(StringComparer.Ordinal);
    static int _attached;

    public static void AttachBackend()
    {
        if (Interlocked.Exchange(ref _attached, 1) != 0) return;
        Events.Raised += e => Dispatcher.UIThread.Post(() => Dispatch(e.Name, e.Payload));
    }

    /// <summary>Subscribe on the UI thread; dispose the result to unsubscribe.</summary>
    public static IDisposable On(string name, Action<object?> handler)
    {
        lock (Handlers)
        {
            if (!Handlers.TryGetValue(name, out var list)) Handlers[name] = list = [];
            list.Add(handler);
        }
        return new Subscription(name, handler);
    }

    public static IDisposable On<T>(string name, Action<T> handler) where T : class =>
        On(name, payload =>
        {
            if (payload is T typed) handler(typed);
        });

    /// <summary>Publish a UI-level event. Safe from any thread; handlers run on the UI thread.</summary>
    public static void Publish(string name, object? payload = null)
    {
        if (Dispatcher.UIThread.CheckAccess()) Dispatch(name, payload);
        else Dispatcher.UIThread.Post(() => Dispatch(name, payload));
    }

    static void Dispatch(string name, object? payload)
    {
        Action<object?>[] snapshot;
        lock (Handlers)
        {
            if (!Handlers.TryGetValue(name, out var list) || list.Count == 0) return;
            snapshot = list.ToArray();
        }
        foreach (var handler in snapshot)
        {
            try { handler(payload); }
            catch (Exception e) { Log.Error($"UI event handler for {name} failed: {e}"); }
        }
    }

    sealed class Subscription(string name, Action<object?> handler) : IDisposable
    {
        bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            lock (Handlers)
            {
                if (Handlers.TryGetValue(name, out var list)) list.Remove(handler);
            }
        }
    }
}
