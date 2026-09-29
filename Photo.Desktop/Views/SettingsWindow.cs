using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Photo.Desktop.Community;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;
using Photo.Desktop.Views.Dialogs;

namespace Photo.Desktop.Views;

/// <summary>Settings window (Settings.vue): tabs for general, browse, grid, viewer, search, advanced, Community, shortcuts and about.</summary>
public sealed class SettingsWindow : Window
{
    static SettingsWindow? _instance;
    static Loc L => Loc.Instance;
    static GeneralSettings S => UiSettings.Instance.Settings;

    static readonly string[] Tabs =
    [
        "settings.general.title", "settings.browse.title", "settings.grid.title", "settings.image_view.title",
        "settings.image_search.title", "settings.advanced.title", "community.title", "settings.shortcuts.title", "settings.about.title",
    ];

    readonly StackPanel _tabList = new() { Spacing = 2 };
    readonly StackPanel _page = new() { Spacing = 8 };
    readonly ScrollViewer _scroll;
    readonly DialogHost _dialogs = new();
    bool _downloading;
    double _downloadProgress;
    long _downloadedBytes, _totalBytes;
    IDisposable? _progressSub;

    public static void Open(Window owner, int? tab = null)
    {
        if (tab is { } t) S.TabIndex = t;
        if (_instance is not null)
        {
            _instance.Render();
            _instance.Activate();
            return;
        }
        _instance = new SettingsWindow();
        _instance.Closed += (_, _) => _instance = null;
        _instance.Show(owner);
    }

    SettingsWindow()
    {
        Title = L.Get("sidebar.settings");
        Width = 720;
        Height = 640;
        MinWidth = 600;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        try { Icon = new WindowIcon(global::Avalonia.Platform.AssetLoader.Open(new Uri("avares://Photo.Desktop/Assets/icon.ico"))); } catch { }
        this.Bind(BackgroundProperty, this.GetResourceObservable("Base300Brush"));
        this.Bind(ForegroundProperty, this.GetResourceObservable("BaseContent70Brush"));

        var sidebar = new Border { Width = 160, Margin = new Thickness(4), Padding = new Thickness(8), CornerRadius = new CornerRadius(8), Child = new ScrollViewer { Content = _tabList } };
        sidebar.Bind(Border.BackgroundProperty, sidebar.GetResourceObservable("Base200_30Brush"));
        _scroll = new ScrollViewer { Content = _page, Padding = new Thickness(8, 8, 12, 8), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var body = new DockPanel();
        DockPanel.SetDock(sidebar, Dock.Left);
        body.Children.Add(sidebar);
        body.Children.Add(_scroll);
        var root = new DockPanel();
        root.Children.Add(body);
        var layers = new Panel();
        layers.Children.Add(root);
        layers.Children.Add(new ToastLayer());
        layers.Children.Add(_dialogs);
        Content = layers;
        Services.Dialogs.Register(this, _dialogs);

        KeyDown += OnKey;
        UiSettings.Instance.PropertyChanged += OnAnySettingChanged;
        L.LanguageChanged += OnLanguageChanged;
        _progressSub = AppEvents.On("image_search_model_download_progress", OnDownloadProgress);
        CommunitySession.Instance.PropertyChanged += OnCommunityChanged;
        Closed += (_, _) =>
        {
            UiSettings.Instance.PropertyChanged -= OnAnySettingChanged;
            L.LanguageChanged -= OnLanguageChanged;
            _progressSub?.Dispose();
            CommunitySession.Instance.PropertyChanged -= OnCommunityChanged;
        };
        WindowSetup.Apply(this);
        WindowStateStore.Track(this, "settings");
        Render();
    }

    void OnLanguageChanged()
    {
        Title = L.Get("sidebar.settings");
        Render();
    }

    void OnAnySettingChanged(object? sender, PropertyChangedEventArgs e) { }

    void OnKey(object? sender, KeyEventArgs e)
    {
        if (_dialogs.HasDialog) return;
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
        else if (e.Key == Key.Tab && e.Source is not TextBox)
        {
            S.TabIndex = (S.TabIndex + 1) % Tabs.Length;
            Render();
            e.Handled = true;
        }
    }

    // ---------------------------------------------------------------------------------
    // Building blocks
    // ---------------------------------------------------------------------------------

    void Render()
    {
        _tabList.Children.Clear();
        int tab = Math.Clamp(S.TabIndex, 0, Tabs.Length - 1);
        for (int i = 0; i < Tabs.Length; i++)
        {
            int index = i;
            var b = new Button { Classes = { "sidebar", "compact" }, Margin = new Thickness(0), Padding = new Thickness(12, 0), Content = new TextBlock { Text = L.Get(Tabs[i]), FontWeight = FontWeight.Medium } };
            b.Classes.Set("selected", i == tab);
            b.Click += (_, _) =>
            {
                S.TabIndex = index;
                Render();
            };
            _tabList.Children.Add(b);
        }
        _page.Children.Clear();
        // In the same order as Tabs.
        Action[] pages = [GeneralTab, BrowseTab, GridTab, ViewerTab, SearchTab, AdvancedTab, CommunityTab, ShortcutsTab, AboutTab];
        pages[tab]();
        _scroll.Offset = default;
    }

    StackPanel Section(string titleKey)
    {
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(new TextBlock { Text = L.Get(titleKey).ToUpperInvariant(), Classes = { "caption" }, Margin = new Thickness(0, 0, 0, 4) });
        var border = new Border { Padding = new Thickness(8), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = stack };
        border.Bind(Border.BackgroundProperty, border.GetResourceObservable("Base300_30Brush"));
        border.Bind(Border.BorderBrushProperty, border.GetResourceObservable("BaseContent5Brush"));
        _page.Children.Add(border);
        return stack;
    }

    static void Row(StackPanel section, string label, Control control, string? hint = null, Control? badge = null)
    {
        var texts = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        head.Children.Add(new TextBlock { Text = label, FontSize = 13, TextWrapping = TextWrapping.Wrap });
        if (badge is not null) head.Children.Add(badge);
        texts.Children.Add(head);
        if (!string.IsNullOrEmpty(hint)) texts.Children.Add(new TextBlock { Text = hint, FontSize = 12, Opacity = 0.35, TextWrapping = TextWrapping.Wrap });
        control.VerticalAlignment = VerticalAlignment.Center;
        control.Margin = new Thickness(16, 0, 0, 0);
        var row = new DockPanel { Margin = new Thickness(4, 4) };
        DockPanel.SetDock(control, Dock.Right);
        row.Children.Add(control);
        row.Children.Add(texts);
        section.Children.Add(row);
    }

    /// <summary>A select bound to a setting: <paramref name="values"/> pairs with the localized labels.</summary>
    static ComboBox Select<T>(IReadOnlyList<string> labels, IReadOnlyList<T> values, T current, Action<T> set, double minWidth = 140, bool enabled = true)
    {
        int count = Math.Min(labels.Count, values.Count);
        var combo = new ComboBox { MinWidth = minWidth, FontSize = 13, ItemsSource = labels.Take(count).ToList(), IsEnabled = enabled };
        combo.SelectedIndex = Math.Max(0, values.Take(count).ToList().IndexOf(current));
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex >= 0 && combo.SelectedIndex < count) set(values[combo.SelectedIndex]);
        };
        return combo;
    }

    static ComboBox SelectIndex(string labelsKey, int current, Action<int> set, double minWidth = 140, bool enabled = true)
    {
        var labels = L.Array(labelsKey);
        return Select(labels, Enumerable.Range(0, labels.Count).ToList(), current, set, minWidth, enabled);
    }

    static ToggleSwitch Toggle(bool value, Action<bool> set, bool enabled = true)
    {
        var t = new ToggleSwitch { IsChecked = value, OnContent = "", OffContent = "", IsEnabled = enabled, MinWidth = 0 };
        t.IsCheckedChanged += (_, _) => set(t.IsChecked == true);
        return t;
    }

    static Button ActionButton(string text, Action click, bool enabled = true)
    {
        var b = new Button { Classes = { "btn" }, Content = text, Height = 30, FontSize = 13, IsEnabled = enabled };
        b.Click += (_, _) => click();
        return b;
    }

    static Control Beta()
    {
        var t = new TextBlock { Text = "BETA", FontSize = 10, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        t.Bind(TextBlock.ForegroundProperty, t.GetResourceObservable("WarningBrush"));
        var b = new Border { Child = t, Padding = new Thickness(6, 1), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };
        b.Bind(Border.BorderBrushProperty, b.GetResourceObservable("Warning20Brush"));
        b.Bind(Border.BackgroundProperty, b.GetResourceObservable("Warning20Brush"));
        return b;
    }

    // ---------------------------------------------------------------------------------
    // Tabs
    // ---------------------------------------------------------------------------------

    void OnCommunityChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (S.TabIndex == 6) Dispatcher.UIThread.Post(Render);
    }

    /// <summary>The optional Community connection: sign in through the browser, see who is signed in, sign out.</summary>
    void CommunityTab()
    {
        var session = CommunitySession.Instance;
        var account = Section("community.section_account");
        AccountRows(account, session);
        ShareSummaryRow(account);
        ConnectionRows(Section("community.section_connection"), session);
    }

    static void AccountRows(StackPanel account, CommunitySession session)
    {
        if (session.IsSignedIn) SignedInRows(account, session);
        else SignedOutRow(account, session);
        ProblemRow(account, session.Problem);
    }

    /// <summary>Sign in, or cancel while the browser is open.</summary>
    static void SignedOutRow(StackPanel account, CommunitySession session)
    {
        if (session.IsBusy) Row(account, L.Get("community.sign_in_waiting"), ActionButton(L.Get("community.cancel"), session.CancelSignIn));
        else Row(account, L.Get("community.sign_in"), ActionButton(L.Get("community.sign_in"), () => _ = session.SignInAsync()), L.Get("community.signed_out_hint"));
    }

    static void ProblemRow(StackPanel account, string? problem)
    {
        if (problem is null) return;
        account.Children.Add(new TextBlock { Text = L.T("community.problem", ("message", problem)), FontSize = 12, Opacity = 0.6, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) });
    }

    static void SignedInRows(StackPanel account, CommunitySession session)
    {
        var profile = session.Profile;
        var who = profile is null ? L.Get("community.signed_in") : L.T("community.signed_in_as", ("alias", profile.Alias));
        Row(account, who, ActionButton(L.Get("community.sign_out"), () => _ = session.SignOutAsync()));
        if (profile is not null) Row(account, L.Get("community.tier"), new TextBlock { Text = profile.Tier, FontSize = 13 });
    }

    static void ShareSummaryRow(StackPanel account)
    {
        var shares = ShareQueue.Statuses.Values.ToList();
        if (shares.Count == 0) return;
        int Count(Func<CommunityShare, bool> match) => shares.Count(match);
        var failed = Count(x => x.Status == ShareStatus.Failed);
        Row(account, L.T("community.status_summary",
                ("live", Count(x => x.Status == ShareStatus.Live)),
                ("pending", Count(x => x.Status is ShareStatus.Queued or ShareStatus.Uploading)),
                ("failed", failed)),
            ActionButton(L.Get("community.retry_failed"), () => _ = ShareQueue.RetryFailedAsync(), failed > 0));
    }

    /// <summary>Where Community is; fixed while the AppHost provides it, and the issuer while signed in.</summary>
    static void ConnectionRows(StackPanel connection, CommunitySession session)
    {
        var fixedByHost = CommunityEndpoints.FromEnvironment;
        var endpoints = session.Endpoints;
        Row(connection, L.Get("community.api_url"), UrlBox(endpoints.ApiUrl, v => S.CommunityApiUrl = v, !fixedByHost),
            fixedByHost ? L.Get("community.set_by_apphost") : null);
        Row(connection, L.Get("community.issuer"), UrlBox(endpoints.Issuer, v => S.CommunityIssuer = v, !fixedByHost && !session.IsSignedIn));
    }

    static TextBox UrlBox(string value, Action<string> set, bool enabled)
    {
        var box = new TextBox { Text = value, MinWidth = 280, FontSize = 13, IsEnabled = enabled };
        box.LostFocus += (_, _) => set(box.Text?.Trim() ?? "");
        return box;
    }

    void GeneralTab()
    {
        var language = Section("settings.general.section_language");
        Row(language, L.Get("settings.general.select_language"),
            Select(Loc.Languages.Select(l => l.Name).ToList(), Loc.Languages.Select(l => l.Code).ToList(), S.Language, v => S.Language = v),
            S.Language != "en" ? "Select language" : null);

        var appearance = Section("settings.general.section_appearance");
        Row(appearance, L.Get("settings.general.appearance"), SelectIndex("settings.general.appearance_options", S.Appearance, v =>
        {
            S.Appearance = v;
            Dispatcher.UIThread.Post(Render);
        }));
        var themeKey = S.Appearance == 0 ? "settings.general.theme_options_light" : "settings.general.theme_options_dark";
        Row(appearance, L.Get("settings.general.theme"), SelectIndex(themeKey, S.Appearance == 0 ? S.LightTheme : S.DarkTheme, v =>
        {
            if (S.Appearance == 0) S.LightTheme = v;
            else S.DarkTheme = v;
        }));
        Row(appearance, L.Get("settings.general.font_size"),
            Select(L.Array("settings.general.font_size_options"), UiSettings.ScaleValues, UiSettings.ScaleValues.Contains(S.Scale) ? S.Scale : 1, v => S.Scale = v));

        var ui = Section("settings.general.section_interface");
        Row(ui, L.Get("settings.general.show_tool_tip"), Toggle(S.ShowToolTip, v => S.ShowToolTip = v));
        Row(ui, L.Get("settings.general.show_status_bar"), Toggle(S.ShowStatusBar, v => S.ShowStatusBar = v));
    }

    void BrowseTab()
    {
        var album = Section("settings.browse.section_album");
        Row(album, L.Get("settings.browse.show_subfolder_files"), Toggle(S.ShowSubfolderFiles, v => S.ShowSubfolderFiles = v), L.Get("settings.browse.show_subfolder_files_hint"));
        var display = Section("settings.browse.section_file_display");
        Row(display, L.Get("settings.browse.group_raw_jpeg_pairs"), Toggle(S.GroupRawJpegPairs, v => S.GroupRawJpegPairs = v), L.Get("settings.browse.group_raw_jpeg_pairs_hint"));
        var sorting = Section("settings.browse.section_sorting");
        Row(sorting, L.Get("settings.browse.folder_sort"), SelectIndex("settings.browse.folder_sort_options", S.FolderSort, v => S.FolderSort = v, 160), L.Get("settings.browse.folder_sort_hint"));
        Row(sorting, L.Get("settings.browse.calendar_sort"), SelectIndex("settings.browse.calendar_sort_options", S.CalendarSort, v => S.CalendarSort = v, 160), L.Get("settings.browse.calendar_sort_hint"));
        Row(sorting, L.Get("settings.browse.category_sort"), SelectIndex("settings.browse.category_sort_options", S.CategorySort, v => S.CategorySort = v, 160), L.Get("settings.browse.category_sort_hint"));
    }

    void GridTab()
    {
        var g = S.Grid;
        var grid = Section("settings.grid.section_grid");
        Row(grid, L.Get("settings.grid.style"), SelectIndex("settings.grid.style_options", g.Style, v =>
        {
            g.Style = v;
            Dispatcher.UIThread.Post(Render);
        }));
        Row(grid, L.Get("settings.grid.scaling"), SelectIndex("settings.grid.scaling_options", g.Scaling, v => g.Scaling = v, enabled: g.Style is 0 or 1));
        Row(grid, L.Get("settings.grid.thumbnail_corners"), SelectIndex("settings.grid.thumbnail_corner_options", g.ThumbnailCorners, v => g.ThumbnailCorners = v));
        Row(grid, L.Get("settings.grid.dbl_click_thumbnail"), Select(
            [L.Get("settings.grid.dbl_click_quick_preview"), L.Get("settings.grid.dbl_click_new_window")], ["quickPreview", "newWindow"], S.DblClickAction, v => S.DblClickAction = v, 160));
        Row(grid, L.Get("settings.grid.show_thumbnail_badges"), SelectIndex("settings.grid.thumbnail_badge_options", g.ThumbnailBadge, v => g.ThumbnailBadge = v));
        Row(grid, L.Get("settings.grid.label_primary"), SelectIndex("settings.grid.label_options", g.LabelPrimary, v => g.LabelPrimary = v, enabled: g.Style == 0));
        Row(grid, L.Get("settings.grid.label_secondary"), SelectIndex("settings.grid.label_options", g.LabelSecondary, v => g.LabelSecondary = v, enabled: g.Style == 0));

        var film = Section("settings.grid.filmstrip_view.title");
        Row(film, L.Get("settings.grid.filmstrip_view.preview_position"), SelectIndex("settings.grid.filmstrip_view.preview_position_options", g.PreviewPosition, v => g.PreviewPosition = v));

        var map = Section("settings.grid.section_map");
        int[] markerSizes = [48, 64, 88, 120];
        Row(map, L.Get("settings.grid.map_marker_size"), Select(L.Array("settings.grid.map_marker_size_options"), markerSizes, S.MapMarkerSize, v => S.MapMarkerSize = v));
    }

    void ViewerTab()
    {
        var nav = Section("settings.image_view.section_navigation");
        Row(nav, L.Get("settings.image_view.mouse_wheel"), SelectIndex("settings.image_view.mouse_wheel_options", S.MouseWheelMode, v => S.MouseWheelMode = v));
        Row(nav, L.Get("settings.image_view.navigator_view"), SelectIndex("settings.image_view.navigator_view_options", S.NavigatorViewMode, v => S.NavigatorViewMode = v));
        var sizeLabels = L.Array("settings.image_view.navigator_view_size_options");
        var sizeValues = sizeLabels.Select(l => int.TryParse(l.Split('(').ElementAtOrDefault(1)?.Split("px")[0], out var px) ? px : 240).ToList();
        Row(nav, L.Get("settings.image_view.navigator_view__size"), Select(sizeLabels, sizeValues, S.NavigatorViewSize, v => S.NavigatorViewSize = v));

        var view = Section("settings.image_view.section_view");
        Row(view, L.Get("settings.image_view.view_background"), SelectIndex("settings.image_view.view_background_options", S.ViewBackground, v => S.ViewBackground = v), L.Get("settings.image_view.view_background_hint"));
        Row(view, L.Get("settings.image_view.slide_show_transition"), SelectIndex("settings.image_view.slide_show_transition_options", S.SlideShowTransition, v => S.SlideShowTransition = v));

        var video = Section("settings.image_view.section_video");
        Row(video, L.Get("settings.image_view.auto_play_video"), Toggle(S.AutoPlayVideo, v => S.AutoPlayVideo = v));
        Row(video, L.Get("settings.image_view.loop_video"), Toggle(S.LoopVideo, v => S.LoopVideo = v));
    }

    void SearchTab()
    {
        var search = Section("settings.image_search.search_image");
        var model = S.ImageSearch.Model;
        var modelLabels = L.Array("settings.image_search.search_model_options");
        var modelSelect = Select(modelLabels.Count > 0 ? modelLabels : ["Default", "Multilingual model"], [0, 1], model, v => _ = ChangeModel(v), 150, !_downloading);
        Row(search, L.Get("settings.image_search.search_model"), modelSelect,
            L.Get(model == 1 ? "settings.image_search.multilingual_model_hint" : "settings.image_search.default_model_hint"));
        if (_downloading)
        {
            var progress = new StackPanel { Spacing = 4, Margin = new Thickness(4, 4) };
            var head = new DockPanel();
            var size = new TextBlock { Text = _totalBytes > 0 ? $"{Fmt.FileSize(_downloadedBytes)} / {Fmt.FileSize(_totalBytes)}" : Fmt.FileSize(_downloadedBytes), FontSize = 12, Opacity = 0.4 };
            DockPanel.SetDock(size, Dock.Right);
            head.Children.Add(size);
            head.Children.Add(new TextBlock { Text = L.Get("settings.image_search.downloading_multilingual_model"), FontSize = 12, Opacity = 0.4 });
            progress.Children.Add(head);
            var bar = new DockPanel();
            var cancel = new IconButton { Icon = "close", Size = IconButtonSize.Small, Tooltip = L.Get("msgbox.cancel") };
            cancel.Click += (_, _) => CancelDownload();
            DockPanel.SetDock(cancel, Dock.Right);
            bar.Children.Add(cancel);
            bar.Children.Add(new ProgressBar { Minimum = 0, Maximum = 100, Value = _downloadProgress, VerticalAlignment = VerticalAlignment.Center });
            progress.Children.Add(bar);
            search.Children.Add(progress);
        }
        Row(search, L.Get("settings.image_search.similarity"), SelectIndex("settings.image_search.similarity_options", S.ImageSearch.ThresholdIndex, v => S.ImageSearch.ThresholdIndex = v), L.Get("settings.image_search.similarity_hint"));

        var similar = Section("settings.similar_photos.title");
        Row(similar, L.Get("settings.similar_photos.grouping_strictness"), SelectIndex("settings.similar_photos.grouping_strictness_options", S.SimilarPhotos.GroupingThresholdIndex, v => S.SimilarPhotos.GroupingThresholdIndex = v),
            L.Get("settings.similar_photos.grouping_strictness_hint"));

        var face = Section("settings.face_recognition.title");
        Row(face, L.Get("settings.face_recognition.enable"), Toggle(S.Face.Enabled, v =>
        {
            S.Face.Enabled = v;
            Dispatcher.UIThread.Post(Render);
        }), L.Get("settings.face_recognition.beta_hint"), Beta());
        Row(face, L.Get("settings.face_recognition.similarity"), SelectIndex("settings.face_recognition.cluster_threshold_options", S.Face.ClusterThresholdIndex, v => S.Face.ClusterThresholdIndex = v, enabled: S.Face.Enabled),
            L.Get("settings.face_recognition.cluster_threshold_hint"), Beta());
    }

    void AdvancedTab()
    {
        var cache = Section("settings.advanced.section_thumbnail_cache");
        Row(cache, L.Get("settings.advanced.thumbnail_quality"), Select(L.Array("settings.advanced.thumbnail_quality_options"), [256, 512, 1024], S.ThumbnailSize, v => S.ThumbnailSize = v, 160),
            L.Get("settings.advanced.thumbnail_quality_hint"));
        Row(cache, L.Get("settings.advanced.raw_thumbnail_source"), Select(L.Array("settings.advanced.raw_thumbnail_source_options"), ["processed", "embedded"], S.RawThumbnailSource, v => S.RawThumbnailSource = v, 160),
            L.Get("settings.advanced.raw_thumbnail_source_hint"));

        var map = Section("settings.advanced.section_map");
        Row(map, L.Get("settings.advanced.map_provider"), Select(L.Array("settings.advanced.map_provider_options"), ["global", "tianditu"], S.MapProvider, v => S.MapProvider = v, 160),
            L.Get("settings.advanced.map_provider_hint"));
        var token = new TextBox { Text = S.TiandituToken, Width = 192, FontSize = 13, PlaceholderText = L.Get("settings.advanced.tianditu_token_placeholder") };
        var status = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, MinWidth = 80 };
        void Commit()
        {
            var value = NormalizeToken(token.Text ?? "");
            token.Text = value;
            S.TiandituToken = value;
            status.Text = L.Get(value.Length > 0 ? "settings.advanced.tianditu_token_status_saved" : "settings.advanced.tianditu_token_status_empty");
            if (value.Length > 0) status.Bind(TextBlock.ForegroundProperty, status.GetResourceObservable("SuccessBrush"));
            else status.ClearValue(TextBlock.ForegroundProperty);
        }
        token.LostFocus += (_, _) => Commit();
        token.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Commit();
        };
        token.TextChanged += (_, _) => status.Text = "";
        var tokenRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        tokenRow.Children.Add(token);
        tokenRow.Children.Add(status);
        Row(map, L.Get("settings.advanced.tianditu_token"), tokenRow, L.Get("settings.advanced.tianditu_token_hint"));

        var data = Section("settings.database.section_storage");
        bool custom = false;
        string dir = "";
        try
        {
            custom = Storage.IsUsingCustomDbStorage();
            dir = Storage.GetDbStorageDir();
        }
        catch { }
        var storageButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        storageButtons.Children.Add(ActionButton(L.Get("settings.database.change_location"), () => _ = ChangeStorage()));
        if (custom)
        {
            var reset = new IconButton { Icon = "restore", Size = IconButtonSize.Small, Tooltip = L.Get("settings.database.restore_default_location") };
            reset.Click += (_, _) => _ = ResetStorage();
            storageButtons.Children.Add(reset);
        }
        Row(data, L.Get("settings.database.current_location"), storageButtons, custom ? dir : L.Get("settings.database.system_default"));
        Row(data, L.Get("settings.database.backup_title"), ActionButton(L.Get("settings.database.backup"), () => _ = _dialogs.Show(new BackupDialog())), L.Get("settings.database.backup_hint"));
        Row(data, L.Get("settings.database.restore_title"), ActionButton(L.Get("settings.database.restore"), () => _ = _dialogs.Show(new RestoreDialog())), L.Get("settings.database.restore_hint"));

        var diag = Section("settings.advanced.section_diagnostics");
        Row(diag, L.Get("settings.advanced.debug_mode"), Toggle(S.DebugMode, v => S.DebugMode = v));
    }

    static string NormalizeToken(string value)
    {
        var token = value.Trim();
        var match = System.Text.RegularExpressions.Regex.Match(token, @"[?&]tk=([^&#\s]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var normalized = match.Success ? match.Groups[1].Value : System.Text.RegularExpressions.Regex.Replace(token, "^tk=", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        try { return Uri.UnescapeDataString(normalized); }
        catch { return normalized; }
    }

    static readonly (string Key, (string Id, string Label, int? Background, string? Keys)[] Items)[] ShortcutSections =
    [
        ("global", [("app.sidebar.toggle", "toggle_sidebar", null, null), ("app.preferences", "open_settings", null, null), ("app.scale.increase", "font_increase", null, null),
            ("app.scale.decrease", "font_decrease", null, null), ("app.scale.reset", "font_reset", null, null), ("app.search", "search", null, null)]),
        ("image_browsing", [("view.zoomIn", "thumbnail_increase", null, null), ("view.zoomOut", "thumbnail_decrease", null, null), ("view.previous", "previous_image", null, null),
            ("view.next", "next_image", null, null), ("view.first", "first_image", null, null), ("view.last", "last_image", null, null), ("view.pageUp", "page_up", null, null),
            ("view.pageDown", "page_down", null, null), ("view.quickPreview", "quick_preview", null, null), ("view.close", "close_viewer", null, null),
            ("file.openNewWindow", "open_new_window", null, null), ("file.openExternalApp", "open_external_app", null, null), ("file.editImage", "edit_image", null, null),
            ("file.searchSimilar", "search_similar", null, null)]),
        ("viewing", [("view.zoomIn", "zoom_in", null, null), ("view.zoomOut", "zoom_out", null, null), ("view.zoomFit", "zoom_fit", null, null),
            ("view.cycleBackground", "cycle_background", null, null), ("view.backgroundTheme", "", 0, null), ("view.backgroundBlack", "", 1, null),
            ("view.backgroundDarkGray", "", 2, null), ("view.backgroundMediumGray", "", 3, null), ("view.backgroundLightGray", "", 4, null),
            ("view.backgroundWhite", "", 5, null), ("slideshow.toggle", "toggle_slideshow", null, null)]),
        ("file_actions", [("file.rename", "rename_file", null, null), ("file.moveTo", "move_within_library", null, null), ("file.moveToFolder", "move_to_folder", null, null),
            ("file.copy", "copy_file", null, null), ("file.paste", "paste_file", null, null), ("file.reveal", "reveal_in_file_manager", null, null), ("file.trash", "move_to_trash", null, null)]),
        ("selection", [("file.selectAll", "select_all", null, null), ("file.selectNone", "select_none", null, null), ("file.invertSelection", "invert_selection", null, null)]),
        ("metadata", [("meta.favorite", "toggle_favorite", null, null), ("meta.rating.clear", "set_clear_rating", null, "0 ~ 5"), ("meta.culling.pick", "mark_pick", null, null),
            ("meta.culling.reject", "mark_rejected", null, null), ("meta.culling.unreviewed", "mark_unreviewed", null, null), ("meta.tag", "edit_tags", null, null),
            ("meta.collection", "edit_collections", null, null), ("meta.comment", "edit_comment", null, null), ("meta.rotate", "rotate", null, null),
            ("meta.rotateCounterclockwise", "rotate_counterclockwise", null, null), ("meta.info", "show_info", null, null)]),
    ];

    void ShortcutsTab()
    {
        var backgrounds = L.Array("settings.image_view.view_background_options");
        foreach (var (key, items) in ShortcutSections)
        {
            var section = Section($"settings.shortcuts.sections.{key}");
            var grid = new UniformGrid { Columns = 2 };
            foreach (var (id, label, background, fixedKeys) in items)
            {
                var keys = fixedKeys is not null ? [fixedKeys] : SplitKeys(Shortcuts.Label(id));
                if (keys.Count == 0) continue;
                string text = background is { } b
                    ? $"{L.Get("settings.image_view.view_background")}: {backgrounds.ElementAtOrDefault(b)}"
                    : L.Get($"settings.shortcuts.actions.{(id == "file.reveal" && OperatingSystem.IsMacOS() ? "reveal_in_finder" : label)}");
                var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
                foreach (var k in keys)
                {
                    var chip = new Border { MinWidth = 28, Height = 28, Padding = new Thickness(8, 0), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1),
                        Child = new TextBlock { Text = k, FontSize = 12, FontWeight = FontWeight.SemiBold, Opacity = 0.4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                    chip.Bind(Border.BorderBrushProperty, chip.GetResourceObservable("BaseContent10Brush"));
                    chip.Bind(Border.BackgroundProperty, chip.GetResourceObservable("Base100_30Brush"));
                    chips.Children.Add(chip);
                }
                var row = new DockPanel { Margin = new Thickness(4, 2, 12, 2) };
                DockPanel.SetDock(chips, Dock.Right);
                row.Children.Add(chips);
                row.Children.Add(new TextBlock { Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                grid.Children.Add(row);
            }
            section.Children.Add(grid);
        }
    }

    static List<string> SplitKeys(string label)
    {
        if (string.IsNullOrEmpty(label)) return [];
        if (OperatingSystem.IsMacOS()) return label.Select(c => c.ToString()).ToList();
        // "Ctrl+Shift+P" → Ctrl, Shift, P; a trailing "+" key stays.
        var parts = new List<string>();
        foreach (var part in label.Split('+'))
        {
            if (part.Length == 0) { if (parts.Count == 0 || parts[^1] != "+") parts.Add("+"); continue; }
            parts.Add(part);
        }
        return parts;
    }

    void AboutTab()
    {
        PackageInfo info;
        try { info = PackageInfo.Create(""); }
        catch { info = new PackageInfo { Name = "Talovyn Desktop" }; }
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Margin = new Thickness(8) };
        head.Children.Add(new Image { Source = new global::Avalonia.Media.Imaging.Bitmap(global::Avalonia.Platform.AssetLoader.Open(new Uri("avares://Photo.Desktop/Assets/icon.png"))), Width = 80, Height = 80 });
        var names = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(new TextBlock { Text = string.IsNullOrEmpty(info.Name) ? "Talovyn Desktop" : info.Name, FontSize = 20 });
        names.Children.Add(new TextBlock { Text = L.Get("settings.about.package.app_description"), FontSize = 13, TextWrapping = TextWrapping.Wrap });
        head.Children.Add(names);
        _page.Children.Add(head);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("84,*"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto"), RowSpacing = 12, ColumnSpacing = 12, MaxWidth = 512, HorizontalAlignment = HorizontalAlignment.Left };
        DateTimeOffset? build = null;
        try { build = Utils.ToTimestamp(File.GetLastWriteTimeUtc(typeof(SettingsWindow).Assembly.Location)); } catch { }
        var rows = new (string Key, string Value)[]
        {
            ("settings.about.package.version", string.IsNullOrEmpty(info.CommitHash) ? info.Version : $"{info.Version} ({info.CommitHash})"),
            ("settings.about.package.build_time", Fmt.Timestamp(build, L.Get("format.date_time"))),
            ("settings.about.package.license", info.License ?? ""),
        };
        for (int i = 0; i < rows.Length; i++)
        {
            var label = new TextBlock { Text = L.Get(rows[i].Key), FontSize = 13, Opacity = 0.3 };
            var value = new TextBlock { Text = rows[i].Value, FontSize = 13, TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(label, i);
            Grid.SetRow(value, i);
            Grid.SetColumn(value, 1);
            grid.Children.Add(label);
            grid.Children.Add(value);
        }
        var box = new Border { Padding = new Thickness(16), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = grid, MaxWidth = 512, HorizontalAlignment = HorizontalAlignment.Left };
        box.Bind(Border.BackgroundProperty, box.GetResourceObservable("Base300_30Brush"));
        box.Bind(Border.BorderBrushProperty, box.GetResourceObservable("BaseContent5Brush"));
        _page.Children.Add(box);
    }

    // ---------------------------------------------------------------------------------
    // Actions
    // ---------------------------------------------------------------------------------

    async Task ChangeModel(int model)
    {
        int previous = S.ImageSearch.Model;
        if (model == previous) return;
        var status = AiEngine.Instance.ModelStatus();
        if (model != 1 || status.MultilingualAvailable)
        {
            try
            {
                AiEngine.Instance.SetTextModel(model == 1 ? ImageSearchTextModel.Multilingual : ImageSearchTextModel.Default);
                S.ImageSearch.Model = model;
            }
            catch (Exception e) { Toast.Error(e.Message); }
            Render();
            return;
        }
        bool download = await _dialogs.Show(new MessageBoxDialog(new MessageBoxOptions
        {
            Title = L.Get("settings.image_search.multilingual_model_download_title"),
            Message = L.Get("settings.image_search.multilingual_model_download_message"),
            OkText = L.Get("settings.image_search.download"),
        })) is MessageBoxResult { IsOk: true };
        if (!download)
        {
            Render();
            return;
        }
        _downloading = true;
        _downloadProgress = 0;
        _downloadedBytes = _totalBytes = 0;
        Render();
        try
        {
            await AiEngine.DownloadMultilingualTextModel();
            _downloading = false;
            AiEngine.Instance.SetTextModel(ImageSearchTextModel.Multilingual);
            S.ImageSearch.Model = 1;
        }
        catch (Exception e)
        {
            _downloading = false;
            S.ImageSearch.Model = previous;
            if (!e.Message.Contains("canceled", StringComparison.OrdinalIgnoreCase))
                Toast.Error(string.IsNullOrEmpty(e.Message) ? L.Get("settings.image_search.multilingual_model_download_failed") : e.Message);
        }
        Render();
    }

    void OnDownloadProgress(object? payload)
    {
        if (!_downloading || payload is not Dictionary<string, object?> p) return;
        _downloadProgress = Convert.ToDouble(p.GetValueOrDefault("progress") ?? 0L);
        _downloadedBytes = Convert.ToInt64(p.GetValueOrDefault("downloadedBytes") ?? 0L);
        _totalBytes = Convert.ToInt64(p.GetValueOrDefault("totalBytes") ?? 0L);
        if (S.TabIndex == 4) Render();
    }

    void CancelDownload()
    {
        AiEngine.CancelMultilingualTextModelDownload();
        _downloading = false;
        Render();
    }

    static bool StorageBusy()
    {
        if (LibrarySession.Current.State.Index.Status == 1)
        {
            Toast.Error(L.Get("settings.database.busy_library_indexing"));
            return true;
        }
        if (FaceService.CurrentProgress() is not null)
        {
            Toast.Error(L.Get("settings.database.busy_face_indexing"));
            return true;
        }
        return false;
    }

    async Task ChangeStorage()
    {
        if (StorageBusy()) return;
        bool ok = await _dialogs.Show(new MessageBoxDialog(new MessageBoxOptions
        {
            Title = L.Get("settings.database.prechange_title"),
            Message = L.Get("settings.database.prechange_message"),
            OkText = L.Get("settings.database.change_location_confirm"),
        })) is MessageBoxResult { IsOk: true };
        if (!ok) return;
        var dir = await Services.Dialogs.PickFolder(L.Get("settings.database.change_location"), this);
        if (dir is null) return;
        try
        {
            await Task.Run(() => LibraryOperations.ChangeDbStorageDir(dir));
            Toast.Success(L.Get("settings.database.change_success"));
        }
        catch (Exception e) { Toast.Error(e.Message); }
        Render();
    }

    async Task ResetStorage()
    {
        if (StorageBusy()) return;
        bool ok = await _dialogs.Show(new MessageBoxDialog(new MessageBoxOptions
        {
            Title = L.Get("settings.database.restore_default_confirm_title"),
            Message = L.Get("settings.database.restore_default_confirm_message"),
            OkText = L.Get("settings.database.restore_default_confirm_ok"),
        })) is MessageBoxResult { IsOk: true };
        if (!ok) return;
        try
        {
            await Task.Run(LibraryOperations.ResetDbStorageDir);
            Toast.Success(L.Get("settings.database.restore_default_success"));
        }
        catch (Exception e) { Toast.Error(e.Message); }
        Render();
    }
}
