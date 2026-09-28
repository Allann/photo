using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Models;
using Photo.Desktop.Services;
using Photo.Desktop.ViewModels;
using Photo.Library;

namespace Photo.Desktop.Views;

/// <summary>
/// A modeless photographer-tools shell that follows the selected image without taking ownership
/// of the photographer's inputs.
/// </summary>
public sealed class PhotographyToolsPrototypeWindow : Window
{
    static PhotographyToolsPrototypeWindow? _instance;
    readonly ContentViewModel _content;
    decimal _focalLength = 50, _aperture = 2.8m, _distance = 3, _shutterSpeed = 1m / 125m, _iso = 100;
    int _sensor, _tool;
    bool _syncExif;
    FileItem? _selectedFile;
    string _syncStatus = "Select an image to populate compatible fields.";

    public static void Open(Window owner, ContentViewModel content)
    {
        if (_instance is not null) { _instance.Activate(); return; }
        _instance = new PhotographyToolsPrototypeWindow(content);
        _instance.Show(owner);
    }

    PhotographyToolsPrototypeWindow(ContentViewModel content)
    {
        _content = content;
        _syncExif = UiSettings.Instance.Tools.SyncExif;
        Title = "Photography tools";
        Width = 860; Height = 660; MinWidth = 680; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        try { Icon = new WindowIcon(global::Avalonia.Platform.AssetLoader.Open(new Uri("avares://Photo.Desktop/Assets/icon.ico"))); } catch { }
        this.Bind(BackgroundProperty, this.GetResourceObservable("Base300Brush"));
        this.Bind(ForegroundProperty, this.GetResourceObservable("BaseContent70Brush"));
        WindowSetup.Apply(this);
        _content.SelectedFileChanged += OnSelectedFileChanged;
        _selectedFile = _content.SelectedFile;
        SyncFromSelectedFile();
        Closed += (_, _) => { _content.SelectedFileChanged -= OnSelectedFileChanged; _instance = null; };
        Render();
    }

    void OnSelectedFileChanged(FileItem? file)
    {
        _selectedFile = file;
        if (_syncExif) SyncFromSelectedFile();
        Render();
    }

    void SyncFromSelectedFile()
    {
        if (_selectedFile?.File is not { } file) { _syncStatus = "No selected image."; return; }
        bool applied = false;
        if (ExifNumber(file.EFocalLength) is { } focal and > 0) { _focalLength = (decimal)focal; applied = true; }
        if (ExifNumber(file.EFNumber) is { } aperture and > 0) { _aperture = (decimal)aperture; applied = true; }
        _syncStatus = applied
            ? $"Synced focal length and aperture from {file.Name}. Subject distance remains manual."
            : $"{file.Name} has no compatible focal-length or aperture EXIF.";
    }

    static double? ExifNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var match = Regex.Match(value, @"[-+]?\d+(?:[\.,]\d+)?");
        return match.Success && double.TryParse(match.Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    void Render()
    {
        var toolbar = new DockPanel { Margin = new Thickness(12, 10, 12, 8), LastChildFill = false };
        var title = new StackPanel { Spacing = 2 };
        title.Children.Add(new TextBlock { Text = "Photography tools", FontSize = 20, FontWeight = FontWeight.SemiBold });
        title.Children.Add(new TextBlock { Text = "Tools follow the selected image when EXIF sync is on.", FontSize = 12, Opacity = 0.55 });
        toolbar.Children.Add(title);
        var sync = new ToggleSwitch { IsChecked = _syncExif, OnContent = "Sync EXIF", OffContent = "Sync EXIF", VerticalAlignment = VerticalAlignment.Center };
        sync.IsCheckedChanged += (_, _) =>
        {
            _syncExif = sync.IsChecked == true;
            UiSettings.Instance.Tools.SyncExif = _syncExif;
            if (_syncExif) SyncFromSelectedFile();
            Render();
        };
        DockPanel.SetDock(sync, Dock.Right); toolbar.Children.Add(sync);

        var tools = new StackPanel { Spacing = 4, Margin = new Thickness(8) };
        AddToolButton(tools, 0, "Depth of field", "Guided planner");
        AddToolButton(tools, 1, "Exposure triangle", "Planned");
        AddToolButton(tools, 2, "Field of view", "Planned");
        AddToolButton(tools, 3, "Shot coach", "Optional AI");
        var sidebar = new Border { Width = 190, Padding = new Thickness(6), Child = tools, CornerRadius = new CornerRadius(8), Margin = new Thickness(8) };
        sidebar.Bind(Border.BackgroundProperty, sidebar.GetResourceObservable("Base200_30Brush"));

        var toolContent = new ScrollViewer { Content = _tool == 0 ? DepthOfFieldTool() : PlannedTool(), Margin = new Thickness(8, 4, 16, 16) };
        var shell = new DockPanel();
        DockPanel.SetDock(sidebar, Dock.Left); shell.Children.Add(sidebar); shell.Children.Add(toolContent);
        var root = new DockPanel();
        DockPanel.SetDock(toolbar, Dock.Top); root.Children.Add(toolbar); root.Children.Add(shell);
        Content = root;
    }

    void AddToolButton(StackPanel tools, int tool, string title, string subtitle)
    {
        var label = new StackPanel { Spacing = 1 };
        label.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.Medium });
        label.Children.Add(new TextBlock { Text = subtitle, FontSize = 11, Opacity = 0.5 });
        var button = new Button { Content = label, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 8), Classes = { "sidebar" } };
        button.Classes.Set("selected", _tool == tool);
        button.Click += (_, _) => { _tool = tool; Render(); };
        tools.Children.Add(button);
    }

    Control DepthOfFieldTool()
    {
        var page = new StackPanel { Spacing = 14 };
        page.Children.Add(new TextBlock { Text = "Depth of field", FontSize = 18, FontWeight = FontWeight.SemiBold });
        page.Children.Add(new TextBlock { Text = "A guided planner for checking whether the intended subject and background will both be sharp.", TextWrapping = TextWrapping.Wrap, Opacity = 0.65 });
        page.Children.Add(StatusCard());
        var steps = new StackPanel { Spacing = 10 };
        steps.Children.Add(Step("1. Camera and lens", InputGrid(("Sensor", Sensor()), ("Focal length (mm)", FocalLength()))));
        steps.Children.Add(Step("2. Set the shot", InputGrid(("Aperture", Aperture()), ("Subject distance (m)", Distance()))));
        steps.Children.Add(Step("3. Check focus coverage", ResultCard()));
        page.Children.Add(steps);
        return page;
    }

    Control PlannedTool()
    {
        return _tool switch
        {
            1 => ExposureTriangleTool(),
            2 => FieldOfViewTool(),
            _ => ShotCoachTool(),
        };
    }

    Control ExposureTriangleTool()
    {
        var result = PhotographerTools.CalculateExposureTriangle(new ExposureTriangleInput(
            new Aperture((double)_aperture), new ShutterSpeed((double)_shutterSpeed), new IsoSensitivity((double)_iso)));
        return ToolPage("Exposure triangle", "Balance aperture, shutter speed, and ISO. EXIF sync supplies aperture; the other two inputs remain under your control.",
            InputGrid(("Aperture", Aperture()), ("Shutter (seconds)", ShutterSpeed()), ("ISO", Iso())),
            $"EV100: {result.Ev100:0.##}\nEV at ISO {_iso:0}: {result.EvAtSelectedIso:0.##}");
    }

    Control FieldOfViewTool()
    {
        var sensor = _sensor switch { 1 => new SensorSize(23.5, 15.6), 2 => new SensorSize(17.3, 13), _ => SensorSize.FullFrame };
        var horizontal = PhotographerTools.AngleOfView(sensor.WidthMillimetres, new FocalLength((double)_focalLength));
        var vertical = PhotographerTools.AngleOfView(sensor.HeightMillimetres, new FocalLength((double)_focalLength));
        return ToolPage("Field of view", "Use the selected image's focal length or compare lenses before a shoot.",
            InputGrid(("Sensor", Sensor()), ("Focal length (mm)", FocalLength())),
            $"Horizontal angle: {horizontal:0.#}°\nVertical angle: {vertical:0.#}°");
    }

    Control ShotCoachTool()
    {
        var enabled = new ToggleSwitch { IsChecked = UiSettings.Instance.Tools.UseAiContext, OnContent = "Use AI context", OffContent = "Use AI context" };
        enabled.IsCheckedChanged += (_, _) => { UiSettings.Instance.Tools.UseAiContext = enabled.IsChecked == true; Render(); };
        string description = _selectedFile?.File.EDescription is { Length: > 0 } text
            ? $"Selected image description: {text}"
            : "No indexed image description is available for this selection.";
        return ShotCoachPage("Shot coach", "Optional AI context can inform suggestions, but never changes tool values or image metadata.", enabled, description);
    }

    Control ToolPage(string title, string description, Control input, string result)
    {
        var page = new StackPanel { Spacing = 14 };
        page.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold });
        page.Children.Add(new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap, Opacity = 0.65 });
        page.Children.Add(StatusCard());
        page.Children.Add(Step("Inputs", input));
        page.Children.Add(Step("Result", new TextBlock { Text = result, TextWrapping = TextWrapping.Wrap }));
        return page;
    }

    Control ShotCoachPage(string title, string description, Control setting, string context)
    {
        var page = new StackPanel { Spacing = 14 };
        page.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold });
        page.Children.Add(new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap, Opacity = 0.65 });
        page.Children.Add(Step("AI context", setting));
        page.Children.Add(Step("Selected image", new TextBlock { Text = context, TextWrapping = TextWrapping.Wrap }));
        return page;
    }

    Control StatusCard()
    {
        var status = new TextBlock { Text = _syncExif ? _syncStatus : "EXIF sync is off. Image selections will not change this tool's values.", TextWrapping = TextWrapping.Wrap, Opacity = 0.7 };
        var card = new Border { Child = status, Padding = new Thickness(10), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
        card.Bind(Border.BackgroundProperty, card.GetResourceObservable("Base200_30Brush"));
        card.Bind(Border.BorderBrushProperty, card.GetResourceObservable("BaseContent5Brush"));
        return card;
    }

    static Control Step(string title, Control body)
    {
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold });
        stack.Children.Add(body);
        return new Border { Child = stack, Padding = new Thickness(14), CornerRadius = new CornerRadius(8) };
    }

    Control InputGrid(params (string Label, Control Input)[] fields)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("150,*"), RowDefinitions = new RowDefinitions(string.Join(',', Enumerable.Repeat("Auto", fields.Length))), RowSpacing = 8, ColumnSpacing = 10 };
        for (int row = 0; row < fields.Length; row++)
        {
            var label = new TextBlock { Text = fields[row].Label, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7 };
            Grid.SetRow(label, row); grid.Children.Add(label);
            Grid.SetRow(fields[row].Input, row); Grid.SetColumn(fields[row].Input, 1); grid.Children.Add(fields[row].Input);
        }
        return grid;
    }

    Control ResultCard()
    {
        var sensor = _sensor switch { 1 => new SensorSize(23.5, 15.6), 2 => new SensorSize(17.3, 13), _ => SensorSize.FullFrame };
        var value = PhotographerTools.CalculateDepthOfField(new DepthOfFieldInput(sensor, new FocalLength((double)_focalLength), new Aperture((double)_aperture), new SubjectDistance((double)_distance)));
        string far = double.IsPositiveInfinity(value.FarFocusDistanceMetres) ? "∞" : $"{value.FarFocusDistanceMetres:0.##} m";
        return new TextBlock { Text = $"Focus range: {value.NearFocusDistanceMetres:0.##} m — {far}\nDepth of field: {value.NearDepthOfFieldMetres:0.##} m near · {(double.IsPositiveInfinity(value.FarDepthOfFieldMetres) ? "∞" : $"{value.FarDepthOfFieldMetres:0.##} m")} far\nAngle of view: {value.HorizontalAngleOfViewDegrees:0.#}° horizontal · {value.VerticalAngleOfViewDegrees:0.#}° vertical\nHyperfocal: {value.HyperfocalDistanceMetres:0.##} m", TextWrapping = TextWrapping.Wrap };
    }

    ComboBox Sensor()
    {
        var control = new ComboBox { ItemsSource = new[] { "Full frame (36 × 24 mm)", "APS-C (23.5 × 15.6 mm)", "Micro Four Thirds (17.3 × 13 mm)" }, SelectedIndex = _sensor };
        control.SelectionChanged += (_, _) => { _sensor = Math.Max(0, control.SelectedIndex); Render(); };
        return control;
    }

    NumericUpDown FocalLength() => Number(_focalLength, 1, 1200, "0", value => _focalLength = value);
    NumericUpDown Aperture() => Number(_aperture, 0.7m, 64, "0.0#", value => _aperture = value);
    NumericUpDown Distance() => Number(_distance, 0.1m, 10000, "0.0#", value => _distance = value);
    NumericUpDown ShutterSpeed() => Number(_shutterSpeed, 0.0001m, 3600, "0.####", value => _shutterSpeed = value);
    NumericUpDown Iso() => Number(_iso, 1, 204800, "0", value => _iso = value);

    NumericUpDown Number(decimal value, decimal minimum, decimal maximum, string format, Action<decimal> set)
    {
        var control = new NumericUpDown { Value = value, Minimum = minimum, Maximum = maximum, Increment = 0.1m, FormatString = format, ShowButtonSpinner = true };
        control.ValueChanged += (_, e) => { if (e.NewValue is { } changed) { set(changed); Render(); } };
        return control;
    }
}
