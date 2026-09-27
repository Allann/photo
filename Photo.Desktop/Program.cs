using System.Globalization;
using Avalonia;

namespace Photo.Desktop;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error($"Unhandled exception: {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error($"Unobserved task exception: {e.Exception}");
            e.SetObserved();
        };

        StartBackend();
        try
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            App.Shutdown();
        }
    }

    /// <summary>Same startup sequence as the web host: database, video cache, AI models, folder sync.</summary>
    static void StartBackend()
    {
        try { Database.CreateDb(); }
        catch (Exception e) { Log.Error($"Failed to initialize database: {e.Message}"); }

        Video.InitVideoCache();

        // Load the CLIP models in the background; search reports "not loaded" until they are ready.
        _ = Task.Run(() =>
        {
            try
            {
                AiEngine.Instance.LoadModels();
                Log.Info("AI Engine started successfully");
                SubjectIndexer.Schedule();
            }
            catch (Exception e) { Log.Error($"Failed to start AI Engine: {e.Message}"); }
        });

        if (!Database.IsDatabaseCorrupted())
        {
            Utils.StartFolderMtimeSync();
            // One-time EXIF re-read of folders queued by a migration after extraction fixes.
            _ = Task.Run(() =>
            {
                try
                {
                    int n = Photo.Library.Data.AFile.RefreshOutdatedMetadata();
                    if (n > 0) Log.Info($"Refreshed metadata of {n} files");
                }
                catch (Exception e) { Log.Error($"Metadata refresh failed: {e.Message}"); }
            });
        }
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .WithInterFont()
        .LogToTrace();
}
