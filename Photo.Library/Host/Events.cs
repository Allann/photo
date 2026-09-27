namespace Photo.Library.Host;

/// <summary>One backend notification (the equivalent of Tauri's app.emit).</summary>
/// <param name="Target">A window label when only that window's listeners should react; null for a broadcast.</param>
public sealed record AppEvent(string Name, object? Payload, string? Target);

/// <summary>
/// Backend → UI notifications. Raised on the emitting (usually background) thread; each host
/// marshals to its own UI thread or transport.
/// </summary>
public static class Events
{
    public static event Action<AppEvent>? Raised;

    public static void Emit(string name, object? payload) => Raise(new AppEvent(name, payload, null));

    static void Raise(AppEvent e)
    {
        var handlers = Raised;
        if (handlers is null) return;
        foreach (var handler in handlers.GetInvocationList().Cast<Action<AppEvent>>())
        {
            try { handler(e); }
            catch (Exception ex) { Log.Error($"Event handler for {e.Name} failed: {ex.Message}"); }
        }
    }
}
