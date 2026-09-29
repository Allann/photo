using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Photo.Desktop.Services;

/// <summary>Base for settings sections: any change anywhere schedules a save of the whole store.</summary>
public abstract class SettingsNode : ObservableObject
{
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        UiSettings.NotifyChanged(this, e.PropertyName);
    }
}

public sealed partial class MainSettings : SettingsNode
{
    [ObservableProperty] public partial int SidebarIndex { get; set; } = Sidebar.Album;
    [ObservableProperty] public partial int MaxLibraryCount { get; set; } = 20;
    [ObservableProperty] public partial int MaxCollectionCount { get; set; } = 100;
    [ObservableProperty] public partial int SelectionChunkSize { get; set; } = 200;
}

public sealed partial class ContentSettings : SettingsNode
{
    [ObservableProperty] public partial double FilmStripPaneHeight { get; set; } = 160;
}

public sealed partial class LeftPanelSettings : SettingsNode
{
    [ObservableProperty] public partial bool Show { get; set; }
    [ObservableProperty] public partial double Width { get; set; } = 320;
}

public sealed partial class CollectionTraySettings : SettingsNode
{
    [ObservableProperty] public partial bool Expanded { get; set; }
    [ObservableProperty] public partial double Height { get; set; } = 220;
}

public sealed partial class RightPanelSettings : SettingsNode
{
    [ObservableProperty] public partial bool Show { get; set; }
    [ObservableProperty] public partial double Width { get; set; } = 360;
    /// <summary>"info" | "dedup".</summary>
    [ObservableProperty] public partial string Mode { get; set; } = "info";
}

public sealed partial class DedupSettings : SettingsNode
{
    /// <summary>"duplicates" | "similar".</summary>
    [ObservableProperty] public partial string ActiveTab { get; set; } = "duplicates";
    [ObservableProperty] public partial double DuplicateSetsHeight { get; set; } = 50;
}

public sealed partial class InfoPanelSettings : SettingsNode
{
    [ObservableProperty] public partial bool ShowPreview { get; set; } = true;
    /// <summary>"thumbnail" | "histogram".</summary>
    [ObservableProperty] public partial string PreviewMode { get; set; } = "thumbnail";
    [ObservableProperty] public partial double PreviewScale { get; set; } = 1;
    /// <summary>Histogram channel mask (L=1, R=2, G=4, B=8).</summary>
    [ObservableProperty] public partial int HistogramChannels { get; set; } = 15;
    [ObservableProperty] public partial bool ShowBasicInfo { get; set; } = true;
    [ObservableProperty] public partial bool ShowMetadata { get; set; } = true;
    [ObservableProperty] public partial bool ShowAllMetadata { get; set; }
    [ObservableProperty] public partial bool ShowMap { get; set; } = true;
    /// <summary>0: standard, 2: satellite.</summary>
    [ObservableProperty] public partial int MapTheme { get; set; }
}

public sealed partial class SearchSettings : SettingsNode
{
    [ObservableProperty] public partial int MaxSearchHistory { get; set; } = 20;
    /// <summary>File type bitmask (0: all, 1: image, 2: video, 4: raw).</summary>
    [ObservableProperty] public partial int FileType { get; set; }
    [ObservableProperty] public partial int SortType { get; set; }
    /// <summary>0: ascending, 1: descending.</summary>
    [ObservableProperty] public partial int SortOrder { get; set; }
    /// <summary>See <see cref="GroupBy"/>.</summary>
    [ObservableProperty] public partial int GroupBy { get; set; }
}

public sealed partial class CalendarSettings : SettingsNode
{
    /// <summary>"years" | "months" | "days".</summary>
    [ObservableProperty] public partial string View { get; set; } = "years";
}

public sealed partial class CameraSettings : SettingsNode
{
    [ObservableProperty] public partial bool IsCamera { get; set; } = true;
}

public sealed partial class MediaViewerSettings : SettingsNode
{
    [ObservableProperty] public partial bool IsZoomFit { get; set; } = true;
    [ObservableProperty] public partial bool IsPinned { get; set; } = true;
    [ObservableProperty] public partial string PinnedPosition { get; set; } = "top";
}

public sealed partial class VideoSettings : SettingsNode
{
    [ObservableProperty] public partial bool Muted { get; set; }
    [ObservableProperty] public partial double Volume { get; set; } = 1.0;
}

public sealed partial class ImageAdjustSettings : SettingsNode
{
    [ObservableProperty] public partial double Brightness { get; set; }
    [ObservableProperty] public partial double Contrast { get; set; }
    [ObservableProperty] public partial double Saturation { get; set; } = 100;
    [ObservableProperty] public partial double Hue { get; set; }
    [ObservableProperty] public partial double Blur { get; set; }
    [ObservableProperty] public partial string Filter { get; set; } = "";
}

public sealed partial class ImageEditorSettings : SettingsNode
{
    /// <summary>"edit" | "adjust".</summary>
    [ObservableProperty] public partial string Tab { get; set; } = "edit";
    [ObservableProperty] public partial ImageAdjustSettings Custom { get; set; } = new();
    /// <summary>0: Custom, 1: 1:1, 2: 1:2, 3: 2:3, 4: 3:4, 5: 9:16.</summary>
    [ObservableProperty] public partial int CropShape { get; set; }
    /// <summary>0: overwrite, 1: save as new file.</summary>
    [ObservableProperty] public partial int SaveAs { get; set; }
    /// <summary>0: JPEG, 1: PNG, 2: WEBP.</summary>
    [ObservableProperty] public partial int Format { get; set; }
    /// <summary>0: High (90), 1: Medium (80), 2: Low (60).</summary>
    [ObservableProperty] public partial int Quality { get; set; }
}

public sealed partial class ImageViewerSettings : SettingsNode
{
    [ObservableProperty] public partial bool IsSyncViewport { get; set; }
    [ObservableProperty] public partial bool IsFullScreen { get; set; }
}

public sealed partial class GridSettings : SettingsNode
{
    /// <summary>Grid size slider position (0-1).</summary>
    [ObservableProperty] public partial double SizePosition { get; set; }
    /// <summary>0: card, 1: tile, 2: justified, 3: masonry.</summary>
    [ObservableProperty] public partial int Style { get; set; }
    /// <summary>"grid" | "filmstrip" | "map".</summary>
    [ObservableProperty] public partial string ViewMode { get; set; } = "grid";
    /// <summary>0: fit, 1: crop to fill, 2: stretch.</summary>
    [ObservableProperty] public partial int Scaling { get; set; } = 1;
    /// <summary>0: follow theme, 1: square.</summary>
    [ObservableProperty] public partial int ThumbnailCorners { get; set; }
    [ObservableProperty] public partial int LabelPrimary { get; set; } = 1;
    [ObservableProperty] public partial int LabelSecondary { get; set; } = 3;
    [ObservableProperty] public partial int ThumbnailBadge { get; set; }
    /// <summary>Filmstrip preview position (0: top, 1: bottom, 2: left, 3: right).</summary>
    [ObservableProperty] public partial int PreviewPosition { get; set; } = 1;
}

public sealed class ExternalApp
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
}

public sealed class ExternalAppGroup
{
    public string? DefaultId { get; set; }
    public List<ExternalApp> Apps { get; set; } = [];
}

public sealed class ExternalAppsSettings
{
    public ExternalAppGroup Image { get; set; } = new();
    public ExternalAppGroup Video { get; set; } = new();
}

public sealed partial class ImageSearchSettings : SettingsNode
{
    /// <summary>0: default English model, 1: multilingual model.</summary>
    [ObservableProperty] public partial int Model { get; set; }
    [ObservableProperty] public partial int ThresholdIndex { get; set; } = 2;
}

public sealed partial class SimilarPhotosSettings : SettingsNode
{
    [ObservableProperty] public partial int GroupingThresholdIndex { get; set; } = 1;
}

public sealed partial class FaceSettings : SettingsNode
{
    [ObservableProperty] public partial bool Enabled { get; set; }
    /// <summary>0: very high, 1: high, 2: medium, 3: low.</summary>
    [ObservableProperty] public partial int ClusterThresholdIndex { get; set; } = 2;
}

public sealed partial class GeneralSettings : SettingsNode
{
    [ObservableProperty] public partial int TabIndex { get; set; }
    [ObservableProperty] public partial string Language { get; set; } = "en";
    /// <summary>0: light, 1: dark.</summary>
    [ObservableProperty] public partial int Appearance { get; set; } = 1;
    [ObservableProperty] public partial int LightTheme { get; set; }
    [ObservableProperty] public partial int DarkTheme { get; set; }
    [ObservableProperty] public partial double Scale { get; set; } = 1;
    [ObservableProperty] public partial bool ShowToolTip { get; set; } = true;
    [ObservableProperty] public partial bool ShowStatusBar { get; set; } = true;
    [ObservableProperty] public partial bool DebugMode { get; set; }
    /// <summary>0: name asc, 1: name desc, 2: date asc, 3: date desc.</summary>
    [ObservableProperty] public partial int FolderSort { get; set; }
    /// <summary>0: taken asc, 1: taken desc, 2: created asc, 3: created desc, 4: modified asc, 5: modified desc.</summary>
    [ObservableProperty] public partial int CalendarSort { get; set; }
    /// <summary>0: name asc, 1: name desc, 2: count asc, 3: count desc.</summary>
    [ObservableProperty] public partial int CategorySort { get; set; }
    [ObservableProperty] public partial bool ShowSubfolderFiles { get; set; }
    [ObservableProperty] public partial bool GroupRawJpegPairs { get; set; }
    /// <summary>Gallery thumbnail quality: 256, 512 or 1024.</summary>
    [ObservableProperty] public partial int ThumbnailSize { get; set; } = 512;
    /// <summary>"processed" | "embedded".</summary>
    [ObservableProperty] public partial string RawThumbnailSource { get; set; } = "processed";
    /// <summary>"global" | "tianditu".</summary>
    [ObservableProperty] public partial string MapProvider { get; set; } = "global";
    [ObservableProperty] public partial string TiandituToken { get; set; } = "";
    /// <summary>Community API base URL; the AppHost's TALOVYN_COMMUNITY_API_URL overrides it.</summary>
    [ObservableProperty] public partial string CommunityApiUrl { get; set; } = "";
    /// <summary>Keycloak realm URL for Community sign-in; the AppHost's TALOVYN_COMMUNITY_ISSUER overrides it.</summary>
    [ObservableProperty] public partial string CommunityIssuer { get; set; } = "";
    [ObservableProperty] public partial int MapMarkerSize { get; set; } = 64;
    [ObservableProperty] public partial GridSettings Grid { get; set; } = new();
    /// <summary>0: previous/next, 1: zoom.</summary>
    [ObservableProperty] public partial int MouseWheelMode { get; set; } = 1;
    [ObservableProperty] public partial int SlideShowInterval { get; set; } = 1;
    /// <summary>0: slide, 1: fade, 2: none.</summary>
    [ObservableProperty] public partial int SlideShowTransition { get; set; }
    /// <summary>0: auto, 1: always show, 2: always hide.</summary>
    [ObservableProperty] public partial int NavigatorViewMode { get; set; }
    [ObservableProperty] public partial int NavigatorViewSize { get; set; } = 240;
    /// <summary>"quickPreview" | "newWindow".</summary>
    [ObservableProperty] public partial string DblClickAction { get; set; } = "quickPreview";
    /// <summary>0: default, 1: black, 2: dark gray, 3: medium gray, 4: light gray, 5: white.</summary>
    [ObservableProperty] public partial int ViewBackground { get; set; }
    [ObservableProperty] public partial bool AutoPlayVideo { get; set; } = true;
    [ObservableProperty] public partial bool LoopVideo { get; set; }
    [ObservableProperty] public partial ExternalAppsSettings ExternalApps { get; set; } = new();
    [ObservableProperty] public partial ImageSearchSettings ImageSearch { get; set; } = new();
    [ObservableProperty] public partial SimilarPhotosSettings SimilarPhotos { get; set; } = new();
    [ObservableProperty] public partial FaceSettings Face { get; set; } = new();
}

/// <summary>Preferences shared by every photographer tool window.</summary>
public sealed partial class PhotographyToolsSettings : SettingsNode
{
    [ObservableProperty] public partial bool SyncExif { get; set; } = true;
    [ObservableProperty] public partial bool UseAiContext { get; set; }
}

/// <summary>
/// App-wide UI preferences (the original configStore). One instance per process, shared by every
/// window; saved to ui-settings.json shortly after any change.
/// </summary>
public sealed partial class UiSettings : SettingsNode
{
    public static readonly double[] ScaleValues = [0.8, 0.9, 1, 1.1, 1.2];

    // Image search thresholds: [Strict, Focused, Standard, Broad].
    public static readonly float[] ImageSearchThresholds = [0.32f, 0.29f, 0.26f, 0.255f];
    public const float SimilarImageSearchThreshold = 0.7f;
    // [Very strict, Strict, Moderate, Relaxed].
    public static readonly float[] SimilarPhotoGroupingThresholds = [0.97f, 0.93f, 0.9f, 0.85f];
    // Cosine distance: [Very High, High, Medium, Low].
    public static readonly float[] FaceClusterThresholds = [0.35f, 0.45f, 0.55f, 0.65f];
    [ObservableProperty] public partial MainSettings Main { get; set; } = new();
    [ObservableProperty] public partial ContentSettings Content { get; set; } = new();
    [ObservableProperty] public partial LeftPanelSettings LeftPanel { get; set; } = new();
    [ObservableProperty] public partial CollectionTraySettings CollectionTray { get; set; } = new();
    [ObservableProperty] public partial RightPanelSettings RightPanel { get; set; } = new();
    [ObservableProperty] public partial DedupSettings Dedup { get; set; } = new();
    [ObservableProperty] public partial InfoPanelSettings InfoPanel { get; set; } = new();
    [ObservableProperty] public partial SearchSettings Search { get; set; } = new();
    [ObservableProperty] public partial CalendarSettings Calendar { get; set; } = new();
    [ObservableProperty] public partial CameraSettings Camera { get; set; } = new();
    [ObservableProperty] public partial MediaViewerSettings MediaViewer { get; set; } = new();
    [ObservableProperty] public partial VideoSettings Video { get; set; } = new();
    [ObservableProperty] public partial ImageEditorSettings ImageEditor { get; set; } = new();
    [ObservableProperty] public partial ImageViewerSettings ImageViewer { get; set; } = new();
    [ObservableProperty] public partial PhotographyToolsSettings Tools { get; set; } = new();
    [ObservableProperty] public partial GeneralSettings Settings { get; set; } = new();

    /// <summary>Raised on the UI thread-agnostic path after any section property changes.</summary>
    public static event Action<SettingsNode, string?>? Changed;

    static UiSettings? _instance;
    static Timer? _saveTimer;
    static bool _loading;
    static readonly object SaveLock = new();

    public static UiSettings Instance => _instance ??= Load();

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    static string FilePath => Path.Combine(Photo.Library.Core.AppConfig.GetAppDataDir(), "ui-settings.json");

    static string LegacyWebStoragePath => Path.Combine(Photo.Library.Core.AppConfig.GetAppDataDir(), "webview-storage.json");

    internal static void NotifyChanged(SettingsNode node, string? property)
    {
        if (_loading) return;
        Changed?.Invoke(node, property);
        ScheduleSave();
    }

    static UiSettings Load()
    {
        _loading = true;
        try
        {
            if (File.Exists(FilePath))
            {
                try { return JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(FilePath), JsonOptions) ?? new(); }
                catch (Exception e) { Photo.Library.Core.Log.Error($"Failed to read UI settings: {e.Message}"); }
            }
            // First run of the native UI: carry over what the webview edition saved (Pinia "configStore").
            if (TryImportLegacy() is { } legacy) return legacy;
            return new UiSettings();
        }
        finally
        {
            _loading = false;
        }
    }

    static UiSettings? TryImportLegacy()
    {
        try
        {
            if (!File.Exists(LegacyWebStoragePath)) return null;
            var storage = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(LegacyWebStoragePath));
            if (storage is null || !storage.TryGetValue("configStore", out var json)) return null;
            var imported = JsonSerializer.Deserialize<UiSettings>(json, JsonOptions);
            if (imported is not null) Photo.Library.Core.Log.Info("Imported UI settings from the webview edition");
            return imported;
        }
        catch (Exception e)
        {
            Photo.Library.Core.Log.Error($"Failed to import legacy UI settings: {e.Message}");
            return null;
        }
    }

    static void ScheduleSave()
    {
        lock (SaveLock)
        {
            _saveTimer ??= new Timer(_ => Save(), null, Timeout.Infinite, Timeout.Infinite);
            _saveTimer.Change(400, Timeout.Infinite);
        }
    }

    public static void Save()
    {
        if (_instance is null) return;
        lock (SaveLock)
        {
            try
            {
                var json = JsonSerializer.Serialize(_instance, JsonOptions);
                Photo.Library.Core.AppConfig.WriteAtomic(FilePath, json);
            }
            catch (Exception e) { Photo.Library.Core.Log.Error($"Failed to save UI settings: {e.Message}"); }
        }
    }

    // ---------------------------------------------------------------------------------
    // Derived helpers (configStore getters)
    // ---------------------------------------------------------------------------------

    public IReadOnlyList<ExternalApp> ExternalAppsFor(string kind) =>
        (kind == "video" ? Settings.ExternalApps.Video : Settings.ExternalApps.Image).Apps;

    public ExternalApp? DefaultExternalApp(string kind)
    {
        var group = kind == "video" ? Settings.ExternalApps.Video : Settings.ExternalApps.Image;
        return group.Apps.FirstOrDefault(a => a.Id == group.DefaultId) ?? group.Apps.FirstOrDefault();
    }

    /// <summary>Normalize and store the external app lists (at most five unique paths per kind).</summary>
    public void SetExternalApps(ExternalAppsSettings apps)
    {
        static ExternalAppGroup Normalize(string kind, ExternalAppGroup? group)
        {
            var paths = new HashSet<string>();
            var list = new List<ExternalApp>();
            foreach (var app in group?.Apps ?? [])
            {
                var path = (app.Path ?? "").Trim();
                if (path.Length == 0 || !paths.Add(path) || list.Count >= 5) continue;
                list.Add(new ExternalApp { Id = $"{kind}:{path}", Name = app.Name ?? "", Path = path });
            }
            var requested = group?.DefaultId ?? "";
            return new ExternalAppGroup
            {
                Apps = list,
                DefaultId = list.Any(a => a.Id == requested) ? requested : list.FirstOrDefault()?.Id,
            };
        }
        Settings.ExternalApps = new ExternalAppsSettings { Image = Normalize("image", apps.Image), Video = Normalize("video", apps.Video) };
    }
}

/// <summary>Sidebar panel indices (constants.ts SIDEBAR).</summary>
public static class Sidebar
{
    public const int Library = 0;
    public const int Album = 1;
    public const int SmartAlbum = 2;
    public const int Search = 3;
    public const int Tag = 4;
    public const int Calendar = 5;
    public const int Person = 6;
    public const int Location = 7;
    public const int Camera = 8;
}

/// <summary>Result grouping options (constants.ts GROUP).</summary>
public static class GroupBy
{
    public const int None = 0;
    public const int Folder = 1;
    public const int Day = 2;
    public const int Month = 3;
    public const int Rating = 4;
    public const int Location = 5;
    public const int Camera = 6;
    public const int Lens = 7;
    public const int Year = 8;
    public const int FileType = 9;
    public const int Culling = 10;
}
