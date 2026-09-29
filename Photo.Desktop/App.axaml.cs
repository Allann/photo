using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Photo.Desktop.Community;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;
using Photo.Desktop.Theming;
using Photo.Desktop.ViewModels;
using Photo.Desktop.Views;

namespace Photo.Desktop;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);

        var settings = UiSettings.Instance;
        Loc.Instance.SetLanguage(settings.Settings.Language);
        ApplyTheme();
        AppEvents.AttachBackend();

        UiSettings.Changed += (node, property) =>
        {
            if (node is not GeneralSettings) return;
            switch (property)
            {
                case nameof(GeneralSettings.Appearance):
                case nameof(GeneralSettings.LightTheme):
                case nameof(GeneralSettings.DarkTheme):
                    global::Avalonia.Threading.Dispatcher.UIThread.Post(ApplyTheme);
                    break;
                case nameof(GeneralSettings.Language):
                    global::Avalonia.Threading.Dispatcher.UIThread.Post(() => Loc.Instance.SetLanguage(UiSettings.Instance.Settings.Language));
                    break;
            }
        };
    }

    static void ApplyTheme()
    {
        var s = UiSettings.Instance.Settings;
        ThemeManager.Apply(s.Appearance, s.LightTheme, s.DarkTheme);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            LibrarySession.Load();
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
            desktop.MainWindow = new MainWindow { DataContext = new MainViewModel() };

            // The optional Community connection: restore a stored session and resume queued Shares.
            ShareQueue.Start();
            _ = CommunitySession.Instance.RestoreAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }

    static int _shutdown;

    /// <summary>Persist state on a normal exit; a crash leaves the index recovery trace behind on purpose.</summary>
    public static void Shutdown()
    {
        if (Interlocked.Exchange(ref _shutdown, 1) != 0) return;
        ShareQueue.Stop();
        try
        {
            var session = LibrarySession.Current;
            if (session.State.Index.Status == 1) session.State.Index.Status = 2;
            Utils.ClearIndexTrace();
            session.SaveNow();
        }
        catch (Exception e) { Log.Error($"Failed to save library state on exit: {e.Message}"); }
        UiSettings.Save();
    }
}
