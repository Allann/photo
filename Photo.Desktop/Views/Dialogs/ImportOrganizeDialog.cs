using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;
using Photo.Desktop.ViewModels.Panels;
using Photo.Desktop.Views.Panels;

namespace Photo.Desktop.Views.Dialogs;

/// <summary>
/// Copy a folder into an album, organized into date folders (ImportOrganizeDialog.vue).
/// Closes with the last <see cref="ImportOrganizeResult"/> (or null when nothing was imported).
/// </summary>
public sealed class ImportOrganizeDialog : ModalDialog
{
    static Loc L => Loc.Instance;
    static readonly string[] Layouts = ["day", "month", "year", "none"];

    readonly Album _album;
    readonly AlbumTreeViewModel _tree = new(AlbumTreeMode.Destination);
    readonly TextBlock _source = new() { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    readonly Button _selectSource = new() { Classes = { "btn", "primary" }, HorizontalAlignment = HorizontalAlignment.Left };
    readonly IconButton _changeSource = new() { Icon = "download", Size = IconButtonSize.Small, IsSelected = true };
    readonly TextBlock _destination = new() { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly Border _treeBox;
    readonly ComboBox _layout = new() { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 12 };
    readonly Grid _summaryGrid = new() { ColumnDefinitions = new ColumnDefinitions("84,*"), ColumnSpacing = 16 };
    readonly TextBlock _summary = new() { FontSize = 12, Opacity = 0.75, VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel _progressPanel = new() { Spacing = 8, IsVisible = false };
    readonly TextBlock _phase = new() { FontSize = 12, Opacity = 0.75 };
    readonly TextBlock _files = new() { FontSize = 12, Opacity = 0.75, HorizontalAlignment = HorizontalAlignment.Right };
    readonly ProgressBar _bar = new() { Minimum = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly TextBlock _imported = new() { FontSize = 12, Opacity = 0.6 }, _skipped = new() { FontSize = 12, Opacity = 0.6 };
    readonly TextBlock _failed = new() { FontSize = 12, IsVisible = false };
    readonly TextBlock _error = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    readonly Button _close = new() { Classes = { "btn" } };
    readonly Button _continue = new() { Classes = { "btn", "primary" } };
    readonly Button _import = new() { Classes = { "btn", "primary" } };
    readonly Button _cancelRun = new() { Classes = { "btn" } };

    string _sourcePath = "";
    (long Count, long Size)? _sourceSummary;
    bool _counting, _running, _completed, _cancelled, _cancelling, _disposed;
    int _sourceRequest;
    List<string> _completedPaths = [];
    ImportOrganizeProgress _progress = new() { Phase = "preparing" };
    ImportOrganizeResult? _result;
    IDisposable? _progressSub, _finishedSub;
    TaskCompletionSource<ImportOrganizeFinished>? _finished;

    public ImportOrganizeDialog(Album album)
    {
        _album = album;
        Title = L.Get("import_organize.import");
        Width = 520;

        // Folders section.
        _selectSource.Content = WithIcon("download", L.Get("album.edit.select_folder"));
        _selectSource.Click += async (_, _) => await ChooseSource();
        _changeSource.Tooltip = L.Get("album.edit.select_folder");
        _changeSource.Click += async (_, _) => await ChooseSource();
        var sourceRow = new DockPanel();
        DockPanel.SetDock(_changeSource, Dock.Right);
        sourceRow.Children.Add(_changeSource);
        sourceRow.Children.Add(_source);
        var sourceCell = new Panel();
        sourceCell.Children.Add(sourceRow);
        sourceCell.Children.Add(_selectSource);

        var treeView = new AlbumTreeView { DataContext = _tree };
        _treeBox = new Border { MaxHeight = 176, Padding = new Thickness(4), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = treeView };
        _treeBox.Bind(Border.BackgroundProperty, _treeBox.GetResourceObservable("Base100_30Brush"));
        _treeBox.Bind(Border.BorderBrushProperty, _treeBox.GetResourceObservable("BaseContent10Brush"));
        var destCell = new StackPanel { Spacing = 8 };
        destCell.Children.Add(_destination);
        destCell.Children.Add(_treeBox);

        _layout.ItemsSource = Layouts.Select(l => L.Get($"import_organize.layout_{l}")).ToList();
        _layout.SelectedIndex = 0;

        var folders = new Grid { ColumnDefinitions = new ColumnDefinitions("84,*"), ColumnSpacing = 16, RowSpacing = 8 };
        AddRow(folders, L.Get("import_organize.source"), sourceCell);
        AddRow(folders, L.Get("import_organize.destination"), destCell);
        AddRow(folders, L.Get("import_organize.folder_layout"), _layout);

        // Status section.
        AddRow(_summaryGrid, L.Get("import_organize.to_import"), _summary);
        var phaseRow = new DockPanel();
        DockPanel.SetDock(_files, Dock.Right);
        phaseRow.Children.Add(_files);
        phaseRow.Children.Add(_phase);
        var counts = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        counts.Children.Add(_imported);
        counts.Children.Add(_skipped);
        _failed.Classes.Add("error");
        _progressPanel.Children.Add(phaseRow);
        _progressPanel.Children.Add(_bar);
        _progressPanel.Children.Add(counts);
        _progressPanel.Children.Add(_failed);
        _error.Classes.Add("error");
        var status = new StackPanel { Spacing = 8 };
        status.Children.Add(_summaryGrid);
        status.Children.Add(_progressPanel);
        status.Children.Add(_error);

        var content = new StackPanel { Spacing = 8 };
        content.Children.Add(Section(L.Get("import_organize.section_folders"), folders));
        content.Children.Add(Section(L.Get("import_organize.section_status"), status));

        // Buttons.
        _close.Click += (_, _) => CloseDialog();
        _continue.Content = L.Get("import_organize.continue");
        _continue.Click += async (_, _) => await ContinueImport();
        _import.Content = L.Get("import_organize.import");
        _import.Click += async (_, _) => await StartImport();
        _cancelRun.Content = L.Get("msgbox.cancel");
        _cancelRun.Click += (_, _) => CancelRun();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(_close);
        buttons.Children.Add(_continue);
        buttons.Children.Add(_import);
        buttons.Children.Add(_cancelRun);

        var root = new StackPanel();
        root.Children.Add(content);
        root.Children.Add(buttons);
        Body = root;

        _tree.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(AlbumTreeViewModel.DestFolderPath)) Render();
        };
        Closed += _ =>
        {
            _disposed = true;
            _sourceRequest++;
            _progressSub?.Dispose();
            _finishedSub?.Dispose();
            _tree.Dispose();
        };
        Render();
        _ = _tree.LoadSingle(album);
    }

    static StackPanel WithIcon(string icon, string text)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        s.Children.Add(new Icon { Kind = icon, Width = 16, Height = 16 });
        s.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return s;
    }

    Border Section(string title, Control body)
    {
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(new TextBlock { Text = title.ToUpperInvariant(), Classes = { "caption" } });
        stack.Children.Add(body);
        var border = new Border { Padding = new Thickness(8), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = stack };
        border.Bind(Border.BackgroundProperty, border.GetResourceObservable("Base300_30Brush"));
        border.Bind(Border.BorderBrushProperty, border.GetResourceObservable("BaseContent5Brush"));
        return border;
    }

    static void AddRow(Grid grid, string label, Control value)
    {
        int row = grid.RowDefinitions.Count;
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var l = new TextBlock { Text = label, FontSize = 11, Opacity = 0.45, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 4, 0, 0) };
        Grid.SetRow(l, row);
        Grid.SetRow(value, row);
        Grid.SetColumn(value, 1);
        grid.Children.Add(l);
        grid.Children.Add(value);
    }

    bool Locked => _running || _completed;
    string DestinationPath => string.IsNullOrEmpty(_tree.DestFolderPath) ? _album.Path : _tree.DestFolderPath!;

    void Render()
    {
        _source.Text = _sourcePath;
        ToolTip.SetTip(_source, _sourcePath);
        ((Control)_source.Parent!).IsVisible = _sourcePath.Length > 0;
        _selectSource.IsVisible = _sourcePath.Length == 0;
        _selectSource.IsEnabled = _changeSource.IsEnabled = !Locked;
        _destination.Text = DestinationPath;
        ToolTip.SetTip(_destination, DestinationPath);
        _treeBox.IsEnabled = !Locked;
        _treeBox.Opacity = Locked ? 0.6 : 1;
        _layout.IsEnabled = !Locked;

        _summaryGrid.IsVisible = !_running && !_completed;
        _summary.Text = _sourcePath.Length == 0 ? L.Get("import_organize.source_placeholder")
            : _counting ? L.Get("album.edit.files_counting")
            : _sourceSummary is { } s ? L.T("album.edit.files_count", ("count", Fmt.Number(s.Count)), ("size", Fmt.FileSize(s.Size)))
            : "—";

        _progressPanel.IsVisible = _running || _completed;
        var p = _progress;
        _phase.Text = _completed ? L.Get(_cancelled ? "import_organize.cancelled" : "import_organize.complete")
            : p.Phase == "preparing" ? L.Get("import_organize.preparing") : L.Get("import_organize.importing");
        _files.Text = L.T("import_organize.files_progress", ("processed", Fmt.Number(p.Processed)), ("total", Fmt.Number(p.Total)), ("size", Fmt.FileSize(p.TotalSize)));
        _bar.IsIndeterminate = _running && p.Phase == "preparing";
        _bar.Maximum = Math.Max(p.Total, 1);
        _bar.Value = p.Processed;
        _imported.Text = L.T("import_organize.imported", ("count", Fmt.Number(p.Imported)));
        _skipped.Text = L.T("import_organize.skipped", ("count", Fmt.Number(p.Skipped)));
        _failed.Text = L.T("import_organize.failed", ("count", Fmt.Number(p.Failed)));
        _failed.IsVisible = p.Failed > 0;

        _close.Content = L.Get(_completed ? "msgbox.close" : "msgbox.cancel");
        _close.IsVisible = !_running;
        _continue.IsVisible = _completed && _cancelled;
        _import.IsVisible = !_running && !_completed;
        _import.IsEnabled = _sourcePath.Length > 0 && !_counting && _tree.DestAlbumId is not null;
        _cancelRun.IsVisible = _running;
        _cancelRun.IsEnabled = !_cancelling;
    }

    void ShowError(string? message)
    {
        _error.Text = message ?? "";
        _error.IsVisible = !string.IsNullOrEmpty(message);
    }

    async Task ChooseSource()
    {
        if (Locked) return;
        var path = await Services.Dialogs.PickFolder(L.Get("album.edit.select_folder"));
        if (path is null || _disposed || Locked) return;
        int request = ++_sourceRequest;
        _sourcePath = path;
        _completedPaths = [];
        _sourceSummary = null;
        ShowError(null);
        _counting = true;
        Render();
        try
        {
            var counts = await Task.Run<Utils.FolderCounts?>(() => { try { return Utils.CountFolderFiles(path); } catch { return null; } });
            if (_disposed || request != _sourceRequest) return;
            if (counts is { } c) _sourceSummary = (c.Images + c.Videos, c.ImageSize + c.VideoSize);
        }
        finally
        {
            if (!_disposed && request == _sourceRequest)
            {
                _counting = false;
                Render();
            }
        }
    }

    async Task StartImport()
    {
        if (_sourcePath.Length == 0 || Locked || _counting) return;
        _running = true;
        ShowError(null);
        _progress = new ImportOrganizeProgress { Phase = "preparing" };
        Render();
        _progressSub = AppEvents.On<ImportOrganizeProgress>("import-organize-progress", p =>
        {
            _progress = p;
            Render();
        });
        _finished = new TaskCompletionSource<ImportOrganizeFinished>();
        _finishedSub = AppEvents.On<ImportOrganizeFinished>("import-organize-finished", f => _finished.TrySetResult(f));
        try
        {
            var albumId = _album.Id ?? throw new PhotoLibraryException("The destination album is not stored yet.");
            string source = _sourcePath, dest = DestinationPath, layout = Layouts[Math.Max(0, _layout.SelectedIndex)];
            var completed = _completedPaths.ToList();
            await Task.Run(() => FileOperations.StartImportAndOrganize(albumId, source, dest, layout, completed));
            var finished = await _finished.Task;
            if (finished.Error is not null) throw new PhotoLibraryException(finished.Error);
            var result = finished.Result ?? new ImportOrganizeResult();
            _result = result;
            _completedPaths = result.CompletedPaths;
            _progress.Total = result.Total;
            _progress.Imported = result.Imported;
            _progress.Skipped = result.Skipped;
            _progress.Failed = result.Failed;
            _cancelled = result.Cancelled;
            _completed = true;
            AppEvents.Publish("import-organize-complete", result);
        }
        catch (Exception e)
        {
            ShowError(LocalizeError(e.Message));
        }
        finally
        {
            _running = false;
            _progressSub?.Dispose();
            _progressSub = null;
            _finishedSub?.Dispose();
            _finishedSub = null;
            if (!_disposed) Render();
        }
    }

    void CancelRun()
    {
        if (_cancelling) return;
        _cancelling = true;
        Render();
        try { FileOperations.CancelImportAndOrganize(); }
        catch (Exception e) { ShowError(LocalizeError(e.Message)); }
        finally
        {
            _cancelling = false;
            Render();
        }
    }

    async Task ContinueImport()
    {
        if (_running) return;
        _completed = false;
        _cancelled = false;
        await StartImport();
    }

    static string LocalizeError(string raw)
    {
        if (raw.Contains("cannot contain one another")) return L.Get("import_organize.error_nested");
        if (raw.Contains("must be inside the album")) return L.Get("import_organize.error_destination_outside");
        if (raw.Contains("source")) return L.Get("import_organize.error_source");
        return L.T("import_organize.error_failed", ("message", raw));
    }

    void CloseDialog()
    {
        if (_running) return;
        Close(_result);
    }

    public override void Cancel()
    {
        if (_running) CancelRun();
        else CloseDialog();
    }

}
