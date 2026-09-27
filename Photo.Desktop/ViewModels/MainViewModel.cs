using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;
using Photo.Desktop.ViewModels.Panels;

namespace Photo.Desktop.ViewModels;

public sealed partial class SidebarButton : ObservableObject
{
    public required int Index { get; init; }
    public required string Icon { get; init; }
    public required string TooltipKey { get; init; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
    [ObservableProperty] public partial bool IsEnabled { get; set; } = true;
    [ObservableProperty] public partial bool IsVisible { get; set; } = true;
}

/// <summary>The main window (Home.vue): sidebar, library switcher, left panel and content.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    public UiSettings Settings { get; } = UiSettings.Instance;
    public ContentViewModel Content { get; }
    public CollectionTrayViewModel CollectionTray { get; }
    public IndexingService Indexing => IndexingService.Instance;

    public ObservableCollection<SidebarButton> SidebarButtons { get; } =
    [
        new() { Index = Sidebar.Library, Icon = "photo-all", TooltipKey = "sidebar.library" },
        new() { Index = Sidebar.Album, Icon = "folders", TooltipKey = "sidebar.album" },
        new() { Index = Sidebar.SmartAlbum, Icon = "folder-cog", TooltipKey = "album.smart_album_list" },
        new() { Index = Sidebar.Search, Icon = "search", TooltipKey = "sidebar.search" },
        new() { Index = Sidebar.Calendar, Icon = "calendar-day", TooltipKey = "sidebar.calendar" },
        new() { Index = Sidebar.Tag, Icon = "tag", TooltipKey = "sidebar.tag" },
        new() { Index = Sidebar.Person, Icon = "user", TooltipKey = "sidebar.people" },
        new() { Index = Sidebar.Location, Icon = "map-pin", TooltipKey = "sidebar.location" },
        new() { Index = Sidebar.Camera, Icon = "camera", TooltipKey = "sidebar.camera" },
    ];

    readonly Dictionary<int, PanelViewModel> _panels = new();

    [ObservableProperty] public partial PanelViewModel? ActivePanel { get; set; }
    [ObservableProperty] public partial bool IsLeftPanelOpen { get; set; }
    [ObservableProperty] public partial bool LibraryEmpty { get; set; }
    /// <summary>null until the startup check ran.</summary>
    [ObservableProperty] public partial bool? DatabaseCorrupted { get; set; }
    [ObservableProperty] public partial bool IsSwitchingLibrary { get; set; }
    [ObservableProperty] public partial string CurrentLibraryName { get; set; } = "";
    [ObservableProperty] public partial AppConfigData? AppConfig { get; set; }
    [ObservableProperty] public partial string? RecoveryFilePath { get; set; }

    public MainViewModel()
    {
        Content = new ContentViewModel();
        CollectionTray = new CollectionTrayViewModel();
        IsLeftPanelOpen = Settings.LeftPanel.Show;
        Settings.Main.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainSettings.SidebarIndex)) SyncSidebar();
        };
        Settings.LeftPanel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LeftPanelSettings.Show)) IsLeftPanelOpen = Settings.LeftPanel.Show;
        };
        Settings.Settings.Face.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(FaceSettings.Enabled)) return;
            if (!Settings.Settings.Face.Enabled && Settings.Main.SidebarIndex == Sidebar.Person) Settings.Main.SidebarIndex = Sidebar.Album;
            SyncSidebar();
        };
        Loc.Instance.LanguageChanged += () => OnPropertyChanged(string.Empty);
        AppEvents.On("albums-refreshed", _ => _ = CheckLibraryEmpty());
        AppEvents.On("libraries-changed", _ => ReloadAppConfig());
        AppEvents.On("add-album-requested", _ =>
        {
            Settings.Main.SidebarIndex = Sidebar.Album;
            Settings.LeftPanel.Show = true;
            if (GetPanel(Sidebar.Album) is AlbumPanelViewModel albums) _ = albums.AddAlbum();
        });
        IndexingService.Instance.RecoveryRequested += path => RecoveryFilePath = path;
        ReloadAppConfig();
        SyncSidebar();
        _ = Startup();
    }

    async Task Startup()
    {
        await CheckLibraryEmpty();
        Nav.Activate(force: true);
        IndexingService.Instance.ResumeIfNeeded();
    }

    void ReloadAppConfig()
    {
        try
        {
            AppConfig = Photo.Library.Core.AppConfig.Load();
            CurrentLibraryName = AppConfig.Libraries.FirstOrDefault(l => l.Id == AppConfig.CurrentLibraryId)?.Name ?? "Library";
        }
        catch (Exception e) { Log.Error($"Failed to load app config: {e.Message}"); }
    }

    public async Task CheckLibraryEmpty()
    {
        bool corrupted = await Task.Run(() => { try { return Database.IsDatabaseCorrupted(); } catch { return false; } });
        DatabaseCorrupted = corrupted;
        if (corrupted)
        {
            LibraryEmpty = false;
            SyncSidebar();
            return;
        }
        int count = await Task.Run(() => { try { return Album.GetAllAlbums().Count; } catch { return -1; } });
        LibraryEmpty = count == 0;
        Content.LibraryEmpty = LibraryEmpty;
        if (LibraryEmpty) Settings.Main.SidebarIndex = Sidebar.Album;
        SyncSidebar();
    }

    void SyncSidebar()
    {
        foreach (var button in SidebarButtons)
        {
            button.IsSelected = button.Index == Settings.Main.SidebarIndex;
            button.IsEnabled = !LibraryEmpty || button.Index == Sidebar.Album;
            button.IsVisible = button.Index != Sidebar.Person || Settings.Settings.Face.Enabled;
        }
        ActivePanel = DatabaseCorrupted == true ? null : GetPanel(Settings.Main.SidebarIndex);
    }

    PanelViewModel GetPanel(int index)
    {
        if (_panels.TryGetValue(index, out var panel)) return panel;
        panel = index switch
        {
            Sidebar.Library => new LibraryPanelViewModel(),
            Sidebar.Album => new AlbumPanelViewModel(Content),
            Sidebar.SmartAlbum => new SmartAlbumPanelViewModel(),
            Sidebar.Search => new SearchPanelViewModel(),
            Sidebar.Calendar => new CalendarPanelViewModel(),
            Sidebar.Tag => new TagPanelViewModel(),
            Sidebar.Person => new PersonPanelViewModel(),
            Sidebar.Location => new LocationPanelViewModel(),
            Sidebar.Camera => new CameraPanelViewModel(),
            _ => new LibraryPanelViewModel(),
        };
        _panels[index] = panel;
        return panel;
    }

    partial void OnActivePanelChanged(PanelViewModel? value) => value?.OnActivated();

    [RelayCommand]
    void ClickSidebar(int index)
    {
        if (DatabaseCorrupted == true) return;
        LibrarySession.Current.ActivePane = "main";
        if (LibraryEmpty && index != Sidebar.Album) return;
        if (Settings.Main.SidebarIndex == index)
        {
            Settings.LeftPanel.Show = !Settings.LeftPanel.Show;
        }
        else
        {
            Settings.LeftPanel.Show = true;
            Settings.Main.SidebarIndex = index;
            Nav.Activate();
        }
    }

    public void ToggleLeftPanel() => Settings.LeftPanel.Show = !Settings.LeftPanel.Show;

    /// <summary>Switch to another library (doSwitchLibrary).</summary>
    public async Task SwitchLibrary(string libraryId)
    {
        if (libraryId == LibrarySession.Current.LibraryId) return;
        IsSwitchingLibrary = true;
        DatabaseCorrupted = null;
        try
        {
            var session = LibrarySession.Current;
            session.SaveNow();
            session.Suspend();
            if (session.State.Index.Status > 0) IndexingService.Instance.CancelAllForSwitch();
            FaceService.Cancel();
            await LibraryOperations.SwitchLibrary(libraryId);
            await OnLibrarySwitched();
        }
        catch (Exception e)
        {
            Log.Error($"Failed to switch library: {e.Message}");
            await CheckLibraryEmpty();
        }
        finally
        {
            IsSwitchingLibrary = false;
        }
    }

    /// <summary>The backend now points at a different library: reload every per-library view.</summary>
    public async Task OnLibrarySwitched()
    {
        LibrarySession.Load();
        IndexingService.Instance.Reload();
        ReloadAppConfig();
        foreach (var panel in _panels.Values) panel.Dispose();
        _panels.Clear();
        CollectionTray.Reload();
        await CheckLibraryEmpty();
        AppEvents.Publish("library-switched");
        Nav.Activate(force: true);
        IndexingService.Instance.ResumeIfNeeded();
    }

    public async Task ContinueRecovery(bool skip)
    {
        var path = RecoveryFilePath;
        RecoveryFilePath = null;
        await IndexingService.Instance.ContinueAfterRecovery(skip ? path : null);
    }

    public void CancelRecovery()
    {
        RecoveryFilePath = null;
        IndexingService.Instance.CancelRecovery();
    }

    public IEnumerable<CatalogLibrary> VisibleLibraries => AppConfig?.Libraries.Where(l => !l.Hidden) ?? [];

    partial void OnAppConfigChanged(AppConfigData? value) => OnPropertyChanged(nameof(VisibleLibraries));
}
