namespace Photo.Desktop.Services;

/// <summary>Library panel items (constants.ts LIB_ITEM).</summary>
public static class LibItem
{
    public const string All = "all-files";
    public const string Favorites = "favorites";
    public const string Today = "on-this-day";
    public const string Ratings = "ratings";
    public const string Culling = "culling";
    public const string Subjects = "subjects";
}

/// <summary>Rating filter sentinels (constants.ts RATE).</summary>
public static class Rate
{
    public const int All = -2;
    public const int None = -1;
    public const int Unrated = 0;
}

/// <summary>
/// Per-library UI state (the original libraryStore): what is selected in each sidebar panel, the
/// indexing queue, search history and custom smart albums. Persisted in app-config.json through
/// <see cref="AppConfig.SaveLibraryState"/>.
/// </summary>
public sealed class LibrarySession
{
    public static LibrarySession Current { get; private set; } = new("default", new LibraryState());

    public string LibraryId { get; }
    public LibraryState State { get; }

    /// <summary>"main" | "collection": which left-pane area drives the content (runtime only).</summary>
    public string ActivePane { get; set; } = "main";

    Timer? _saveTimer;
    readonly object _saveLock = new();
    bool _suspended;

    LibrarySession(string libraryId, LibraryState state)
    {
        LibraryId = libraryId;
        State = state;
    }

    /// <summary>Load the current library's state; an interrupted scan is always resumed as paused.</summary>
    public static LibrarySession Load()
    {
        string id = "default";
        LibraryState state;
        try
        {
            id = AppConfig.Load().CurrentLibraryId;
            state = AppConfig.GetCurrentLibraryState();
        }
        catch (Exception e)
        {
            Log.Error($"Failed to load library state: {e.Message}");
            state = new LibraryState();
        }
        state.Index.PausedAlbumIds = state.Index.PausedAlbumIds.Distinct().ToList();
        var session = new LibrarySession(id, state);
        if (state.Index.Status == 1)
        {
            state.Index.Status = 2;
            session.SaveNow();
        }
        Current = session;
        return session;
    }

    /// <summary>Stop persisting (while switching libraries so a late write cannot clobber the new state).</summary>
    public void Suspend()
    {
        lock (_saveLock)
        {
            _suspended = true;
            _saveTimer?.Change(Timeout.Infinite, Timeout.Infinite);
        }
    }

    public void Save()
    {
        lock (_saveLock)
        {
            if (_suspended) return;
            _saveTimer ??= new Timer(_ => SaveNow(), null, Timeout.Infinite, Timeout.Infinite);
            _saveTimer.Change(300, Timeout.Infinite);
        }
    }

    public void SaveNow()
    {
        lock (_saveLock)
        {
            if (_suspended) return;
            try { AppConfig.SaveLibraryState(LibraryId, State); }
            catch (Exception e) { Log.Error($"Failed to save library state: {e.Message}"); }
        }
    }
}
