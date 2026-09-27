using System.Text.Json;
using Avalonia;
using Avalonia.Controls;

namespace Photo.Desktop.Infrastructure;

/// <summary>Remembers window size, position and maximized state per window kind (the Tauri window-state plugin).</summary>
public static class WindowStateStore
{
    sealed record Entry(int X, int Y, double Width, double Height, bool Maximized);

    static readonly string FilePath = Path.Combine(AppConfig.GetAppDataDir(), "window-state.json");
    static Dictionary<string, Entry>? _entries;

    static Dictionary<string, Entry> Entries
    {
        get
        {
            if (_entries is not null) return _entries;
            try { _entries = JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(FilePath)); }
            catch { }
            return _entries ??= new();
        }
    }

    /// <summary>Restore the saved placement (if it is still on a screen) and save it again on close.</summary>
    public static void Track(Window window, string key)
    {
        if (Entries.TryGetValue(key, out var e) && e.Width > 200 && e.Height > 200)
        {
            window.Width = e.Width;
            window.Height = e.Height;
            var screens = window.Screens.All;
            var rect = new PixelRect(e.X, e.Y, (int)e.Width, (int)e.Height);
            if (screens.Count == 0 || screens.Any(s => s.WorkingArea.Intersects(rect)))
            {
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.Position = new PixelPoint(e.X, e.Y);
            }
            if (e.Maximized) window.WindowState = WindowState.Maximized;
        }
        window.Closing += (_, _) =>
        {
            bool maximized = window.WindowState == WindowState.Maximized;
            var previous = Entries.GetValueOrDefault(key);
            // Keep the restored bounds when closing maximized.
            Entries[key] = maximized && previous is not null
                ? previous with { Maximized = true }
                : new Entry(window.Position.X, window.Position.Y, window.Width, window.Height, maximized);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(Entries));
            }
            catch { }
        };
    }
}
