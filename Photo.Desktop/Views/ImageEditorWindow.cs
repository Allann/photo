using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Models;
using Photo.Desktop.Services;
using Photo.Desktop.ViewModels;

namespace Photo.Desktop.Views;

/// <summary>
/// Image editor (ImageEditor.vue): rotate / flip / straighten / crop / resize, presets and manual adjustments,
/// then save over the original or as a new file through <see cref="ImageUtil.EditImage"/>.
/// </summary>
public sealed class ImageEditorWindow : Window
{
    static ImageEditorWindow? _instance;
    static Loc L => Loc.Instance;
    static ImageEditorSettings Settings => UiSettings.Instance.ImageEditor;
    const int WorkingSize = 2400;

    readonly ContentViewModel _vm;
    FileItem _file;
    readonly EditorCanvas _canvas = new();
    readonly StackPanel _side = new() { Spacing = 8 };
    readonly StackPanel _tabs = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    readonly Border _cropBar;
    readonly Slider _angle = new() { Minimum = -45, Maximum = 45, SmallChange = 1, LargeChange = 5, Width = 240, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _angleText = new() { FontSize = 12, Width = 36, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
    readonly Border _loading;
    readonly ComboBox _format = new() { FontSize = 12, MinWidth = 150 };
    readonly Button _save = new() { Classes = { "btn", "primary" } };
    readonly Button _saveMenu = new() { Classes = { "btn", "primary" }, MinWidth = 0, Padding = new Thickness(6, 0), Content = new Icon { Kind = "arrow-down", Width = 12, Height = 12 } };
    readonly DialogHost _dialogs = new();

    byte[]? _basePixels;
    int _baseW, _baseH;
    Bitmap? _originalBitmap;
    double _fullW, _fullH;
    AdjustValues _adjust = AdjustValues.Natural;
    AdjustValues? _auto;
    string _preset = "natural";
    int _rotate;
    bool _flipX, _flipY, _cropMode, _cropApplied, _processing, _compare, _keepAspect = true;
    int _adjustRequest;
    uint? _resizeW, _resizeH;
    readonly Dictionary<string, Bitmap?> _presetThumbs = new();

    public static void Open(Window owner, ContentViewModel vm, FileItem file)
    {
        if (_instance is not null)
        {
            _instance.LoadFile(file);
            _instance.Activate();
            return;
        }
        _instance = new ImageEditorWindow(vm, file);
        _instance.Closed += (_, _) => _instance = null;
        _instance.Show(owner);
    }

    ImageEditorWindow(ContentViewModel vm, FileItem file)
    {
        _vm = vm;
        _file = file;
        Width = 1200;
        Height = 800;
        MinWidth = 800;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        try { Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Photo.Desktop/Assets/icon.ico"))); } catch { }
        this.Bind(BackgroundProperty, this.GetResourceObservable("Base300Brush"));
        this.Bind(ForegroundProperty, this.GetResourceObservable("BaseContent70Brush"));

        _titleText = new TextBlock();

        // Crop toolbar (angle + cancel / confirm) under the preview while cropping.
        _angle.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty) return;
            _canvas.Angle = Math.Round(_angle.Value);
            _angleText.Text = $"{Math.Round(_angle.Value)}°";
        };
        var cancelCrop = new IconButton { Icon = "close", Size = IconButtonSize.Small, Tooltip = L.Get("msgbox.image_editor.cancel_crop") };
        cancelCrop.Click += (_, _) => CancelCrop();
        var confirmCrop = new IconButton { Icon = "ok", Size = IconButtonSize.Small, IsSelected = true, Tooltip = L.Get("msgbox.image_editor.confirm_crop") };
        confirmCrop.Click += (_, _) => ConfirmCrop();
        var cropRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        cropRow.Children.Add(new TextBlock { Text = L.Get("msgbox.image_editor.angle"), FontSize = 12, Opacity = 0.5, VerticalAlignment = VerticalAlignment.Center });
        cropRow.Children.Add(_angle);
        cropRow.Children.Add(_angleText);
        cropRow.Children.Add(cancelCrop);
        cropRow.Children.Add(confirmCrop);
        _cropBar = new Border { Child = cropRow, Padding = new Thickness(8), IsVisible = false };
        _canvas.CropConfirmed += ConfirmCrop;
        _canvas.CropChanged += () => { if (!_cropMode) return; UpdateResizeBase(); };

        _loading = new Border { Child = new ProgressBar { IsIndeterminate = true, Width = 160, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        var previewArea = new Panel();
        previewArea.Children.Add(_canvas);
        previewArea.Children.Add(_loading);
        var preview = new DockPanel();
        DockPanel.SetDock(_cropBar, Dock.Bottom);
        preview.Children.Add(_cropBar);
        preview.Children.Add(previewArea);
        var previewBox = new Border { Margin = new Thickness(4), CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = preview };
        previewBox.Bind(Border.BackgroundProperty, previewBox.GetResourceObservable("Base200Brush"));

        var sideHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        sideHeader.Children.Add(_tabs);
        var sideScroll = new ScrollViewer { Content = _side, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 8, 0) };
        var side = new DockPanel { Width = 320, Margin = new Thickness(4, 4, 8, 4) };
        DockPanel.SetDock(sideHeader, Dock.Top);
        side.Children.Add(sideHeader);
        side.Children.Add(sideScroll);

        // Bottom bar: cancel, output format (save as), save + mode menu.
        var cancel = new Button { Classes = { "btn" }, Content = L.Get("msgbox.image_editor.cancel") };
        cancel.Click += (_, _) => Close();
        var labels = L.Array("msgbox.image_editor.format_options");
        var qualities = L.Array("msgbox.image_editor.quality_options");
        var formatItems = new List<string>
        {
            $"{labels.ElementAtOrDefault(0)} ({qualities.ElementAtOrDefault(0)})", $"{labels.ElementAtOrDefault(0)} ({qualities.ElementAtOrDefault(1)})",
            $"{labels.ElementAtOrDefault(0)} ({qualities.ElementAtOrDefault(2)})", labels.ElementAtOrDefault(1) ?? "PNG", labels.ElementAtOrDefault(2) ?? "WEBP",
        };
        _format.ItemsSource = formatItems;
        _format.SelectedIndex = Settings.Format == 0 ? Math.Clamp(Settings.Quality, 0, 2) : Settings.Format + 2;
        _format.SelectionChanged += (_, _) =>
        {
            int i = _format.SelectedIndex;
            if (i < 0) return;
            if (i <= 2)
            {
                Settings.Format = 0;
                Settings.Quality = i;
            }
            else
            {
                Settings.Format = i - 2;
                Settings.Quality = 0;
            }
        };
        _save.Click += async (_, _) => await Save();
        _saveMenu.Click += (_, _) =>
        {
            var items = new List<MenuSpec>
            {
                new(L.Get("msgbox.image_editor.overwrite"), () => { Settings.SaveAs = 0; UpdateSave(); }) { Checked = Settings.SaveAs == 0, Disabled = !CanOverwrite },
                new(L.Get("msgbox.image_editor.save_as_new"), () => { Settings.SaveAs = 1; UpdateSave(); }) { Checked = Settings.SaveAs == 1 },
            };
            Menus.Show(_saveMenu, items, placement: PlacementMode.TopEdgeAlignedRight);
        };
        var saveGroup = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 1 };
        saveGroup.Children.Add(_save);
        saveGroup.Children.Add(_saveMenu);
        var bottom = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12, 8) };
        bottom.Children.Add(cancel);
        bottom.Children.Add(_format);
        bottom.Children.Add(saveGroup);

        var body = new DockPanel();
        DockPanel.SetDock(side, Dock.Right);
        body.Children.Add(side);
        body.Children.Add(previewBox);
        var root = new DockPanel();
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        root.Children.Add(body);
        var layers = new Panel();
        layers.Children.Add(root);
        layers.Children.Add(new ToastLayer());
        layers.Children.Add(_dialogs);
        Content = layers;
        Services.Dialogs.Register(this, _dialogs);
        WindowSetup.Apply(this);
        WindowStateStore.Track(this, "editor");
        KeyDown += OnKey;
        LoadFile(file);
    }

    readonly TextBlock _titleText;

    bool CanOverwrite => Fmt.FileExtension(_file.Name).ToLowerInvariant() is "jpg" or "jpeg" or "jfif" or "png" or "webp";
    bool SaveAsNew => Settings.SaveAs == 1 || !CanOverwrite;

    void UpdateSave()
    {
        _save.Content = L.Get(SaveAsNew ? "msgbox.image_editor.save_as_new" : "msgbox.image_editor.overwrite");
        _save.IsEnabled = !_cropMode && !_processing && _basePixels is not null;
        _saveMenu.IsEnabled = CanOverwrite && !_cropMode;
        _format.IsVisible = SaveAsNew;
        _format.IsEnabled = !_cropMode;
    }

    // ---------------------------------------------------------------------------------
    // Loading
    // ---------------------------------------------------------------------------------

    async void LoadFile(FileItem file)
    {
        _file = file;
        Title = $"{L.Get("msgbox.image_editor.title")} - {Fmt.ShortenFilename(file.Name, 32)}";
        _titleText.Text = Title;
        _rotate = ((file.Rotate % 360) + 360) % 360;
        _flipX = _flipY = false;
        _cropMode = _cropApplied = false;
        _adjust = AdjustValues.Natural;
        _auto = null;
        _preset = "natural";
        _resizeW = _resizeH = null;
        _presetThumbs.Clear();
        if (!CanOverwrite || file.IsRaw) Settings.SaveAs = 1;
        _processing = true;
        _loading.IsVisible = true;
        Render();
        var loaded = await ImageLoader.Instance.Load(file);
        if (loaded is null)
        {
            Toast.Error(L.Get("image_viewer.failed"));
            Close();
            return;
        }
        // Bake EXIF orientation into a working copy (downscaled for interactive previews).
        var bitmap = loaded.Bitmap;
        bool swap = loaded.Orientation >= 5;
        double srcW = bitmap.PixelSize.Width, srcH = bitmap.PixelSize.Height;
        _fullW = swap ? srcH : srcW;
        _fullH = swap ? srcW : srcH;
        double scale = Math.Min(1, WorkingSize / Math.Max(_fullW, _fullH));
        _baseW = Math.Max(1, (int)Math.Round(_fullW * scale));
        _baseH = Math.Max(1, (int)Math.Round(_fullH * scale));
        using (var target = new RenderTargetBitmap(new PixelSize(_baseW, _baseH)))
        {
            using (var ctx = target.CreateDrawingContext())
            {
                var m = OrientationMatrix(loaded.Orientation) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(_baseW / 2.0, _baseH / 2.0);
                using (ctx.PushTransform(m))
                using (ctx.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
                    ctx.DrawImage(bitmap, new Rect(bitmap.Size), new Rect(-srcW / 2, -srcH / 2, srcW, srcH));
            }
            _basePixels = new byte[_baseW * _baseH * 4];
            var handle = GCHandle.Alloc(_basePixels, GCHandleType.Pinned);
            try { target.CopyPixels(new PixelRect(0, 0, _baseW, _baseH), handle.AddrOfPinnedObject(), _basePixels.Length, _baseW * 4); }
            finally { handle.Free(); }
        }
        _originalBitmap = ToBitmap(_basePixels, _baseW, _baseH);
        _canvas.SetImage(_originalBitmap, _originalBitmap, _fullW, _fullH);
        _canvas.Rotate = _rotate;
        _canvas.FlipX = _canvas.FlipY = false;
        _canvas.Angle = 0;
        _canvas.CropMode = false;
        _canvas.CropApplied = false;
        _angle.Value = 0;
        _processing = false;
        _loading.IsVisible = false;
        UpdateResizeBase();
        Render();
        _ = BuildPresetThumbs();
    }

    static Matrix OrientationMatrix(int orientation) => orientation switch
    {
        2 => Matrix.CreateScale(-1, 1),
        3 => Matrix.CreateRotation(Math.PI),
        4 => Matrix.CreateScale(1, -1),
        5 => Matrix.CreateRotation(Math.PI / 2) * Matrix.CreateScale(-1, 1),
        6 => Matrix.CreateRotation(Math.PI / 2),
        7 => Matrix.CreateRotation(-Math.PI / 2) * Matrix.CreateScale(-1, 1),
        8 => Matrix.CreateRotation(-Math.PI / 2),
        _ => Matrix.Identity,
    };

    static WriteableBitmap ToBitmap(byte[] pixels, int w, int h)
    {
        var bitmap = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var fb = bitmap.Lock();
        for (int y = 0; y < h; y++) Marshal.Copy(pixels, y * w * 4, fb.Address + y * fb.RowBytes, w * 4);
        return bitmap;
    }

    // ---------------------------------------------------------------------------------
    // Adjustments
    // ---------------------------------------------------------------------------------

    void SetAdjust(AdjustValues values, string? preset = null)
    {
        _adjust = values;
        _preset = preset ?? ResolvePreset(values);
        if (_preset == "custom") Settings.Custom = new ImageAdjustSettings
        {
            Brightness = values.Brightness, Contrast = values.Contrast, Saturation = values.Saturation, Hue = values.Hue, Blur = values.Blur, Filter = values.Filter,
        };
        if (values.IsNatural) _compare = false;
        _canvas.Compare = _compare;
        _ = UpdatePreview();
        Render();
    }

    string ResolvePreset(AdjustValues v)
    {
        if (_auto is not null && _auto == v) return "auto";
        foreach (var (key, values) in AdjustValues.Presets)
            if (values == v) return key;
        return "custom";
    }

    AdjustValues CustomPreset
    {
        get
        {
            var c = Settings.Custom;
            return new AdjustValues((int)c.Brightness, (int)c.Contrast, (int)c.Saturation, (int)c.Hue, (int)c.Blur, c.Filter ?? "");
        }
    }

    AdjustValues AutoValues => _auto ??= _basePixels is null ? AdjustValues.Natural : ImageAdjust.Auto(Sample(_basePixels, _baseW, _baseH, 256).Pixels);

    void SelectPreset(string key)
    {
        var values = key switch
        {
            "auto" => AutoValues,
            "custom" => CustomPreset,
            _ => AdjustValues.Presets.FirstOrDefault(p => p.Key == key).Values ?? AdjustValues.Natural,
        };
        SetAdjust(values, key);
    }

    async Task UpdatePreview()
    {
        if (_basePixels is null) return;
        int request = ++_adjustRequest;
        var values = _adjust;
        var source = _basePixels;
        int w = _baseW, h = _baseH;
        double blurScale = w / Math.Max(1, _fullW);
        var pixels = await Task.Run(() =>
        {
            var copy = (byte[])source.Clone();
            ImageAdjust.Apply(copy, w, h, values, blurScale);
            return copy;
        });
        if (request != _adjustRequest) return;
        _canvas.SetAdjusted(values.IsNatural ? _originalBitmap : ToBitmap(pixels, w, h));
        _histogramSource = values.IsNatural ? _originalBitmap : null;
        if (_histogramHost is not null && Settings.Tab == "adjust")
        {
            var sample = Sample(pixels, w, h, 400);
            _histogramHost.Child = new HistogramView(ToBitmap(sample.Pixels, sample.W, sample.H));
        }
    }

    Bitmap? _histogramSource;
    Border? _histogramHost;

    static (byte[] Pixels, int W, int H) Sample(byte[] pixels, int w, int h, int max)
    {
        double s = Math.Min(1, (double)max / Math.Max(w, h));
        int sw = Math.Max(1, (int)(w * s)), sh = Math.Max(1, (int)(h * s));
        var result = new byte[sw * sh * 4];
        for (int y = 0; y < sh; y++)
        {
            int srcY = Math.Min(h - 1, (int)(y / s));
            for (int x = 0; x < sw; x++)
            {
                int srcX = Math.Min(w - 1, (int)(x / s));
                Buffer.BlockCopy(pixels, (srcY * w + srcX) * 4, result, (y * sw + x) * 4, 4);
            }
        }
        return (result, sw, sh);
    }

    async Task BuildPresetThumbs()
    {
        if (_basePixels is null) return;
        var sample = Sample(_basePixels, _baseW, _baseH, 120);
        var keys = AdjustValues.Presets.Select(p => (p.Key, p.Values)).Prepend(("auto", AutoValues)).Append(("custom", CustomPreset)).ToList();
        var results = await Task.Run(() => keys.Select(k =>
        {
            var copy = (byte[])sample.Pixels.Clone();
            ImageAdjust.Apply(copy, sample.W, sample.H, k.Item2, sample.W / Math.Max(1, _fullW));
            return (k.Item1, copy);
        }).ToList());
        foreach (var (key, pixels) in results) _presetThumbs[key] = ToBitmap(pixels, sample.W, sample.H);
        if (Settings.Tab == "adjust") Render();
    }

    // ---------------------------------------------------------------------------------
    // Transform / crop / resize
    // ---------------------------------------------------------------------------------

    void RotateBy(int delta)
    {
        _rotate = ((_rotate + delta) % 360 + 360) % 360;
        _canvas.Rotate = _rotate;
        UpdateResizeBase();
        Render();
    }

    void StartCrop()
    {
        _cropMode = true;
        _canvas.CropMode = true;
        _cropBar.IsVisible = true;
        ApplyCropShape();
        Render();
    }

    void ApplyCropShape()
    {
        double[] landscape = [0, 1, 4.0 / 3, 3.0 / 2, 16.0 / 10, 16.0 / 9, 2];
        double ratio = landscape[Math.Clamp(Settings.CropShape, 0, landscape.Length - 1)];
        if (ratio > 0 && _portrait) ratio = 1 / ratio;
        _canvas.Aspect = ratio;
    }

    bool _portrait;

    void ConfirmCrop()
    {
        _cropMode = false;
        _cropApplied = true;
        _canvas.CropMode = false;
        _canvas.CropApplied = true;
        _cropBar.IsVisible = false;
        UpdateResizeBase();
        Render();
    }

    void CancelCrop()
    {
        _cropMode = false;
        _canvas.CropMode = false;
        _cropBar.IsVisible = false;
        if (!_cropApplied)
        {
            _angle.Value = 0;
            _canvas.Angle = 0;
        }
        Render();
    }

    void ClearCrop()
    {
        _cropMode = _cropApplied = false;
        _canvas.CropMode = false;
        _canvas.CropApplied = false;
        _cropBar.IsVisible = false;
        _angle.Value = 0;
        _canvas.Angle = 0;
        _canvas.ResetCrop();
        UpdateResizeBase();
        Render();
    }

    Size OutputBase => _canvas.OutputSize;

    void UpdateResizeBase()
    {
        _resizeW = _resizeH = null;
    }

    (uint W, uint H) ResizeTarget
    {
        get
        {
            var b = OutputBase;
            return (_resizeW ?? (uint)Math.Round(b.Width), _resizeH ?? (uint)Math.Round(b.Height));
        }
    }

    bool HasResize
    {
        get
        {
            var b = OutputBase;
            var (w, h) = ResizeTarget;
            return w != (uint)Math.Round(b.Width) || h != (uint)Math.Round(b.Height);
        }
    }

    // ---------------------------------------------------------------------------------
    // Side panel
    // ---------------------------------------------------------------------------------

    void Render()
    {
        _tabs.Children.Clear();
        foreach (var (key, tab) in new[] { ("msgbox.image_editor.tab_edit", "edit"), ("msgbox.image_editor.tab_adjust", "adjust") })
        {
            var t = tab;
            var b = new Button { Classes = { "tab" }, Content = L.Get(key), IsEnabled = !_cropMode && !_processing };
            b.Classes.Set("active", (Settings.Tab == "adjust" ? "adjust" : "edit") == t);
            b.Click += (_, _) =>
            {
                Settings.Tab = t;
                if (t != "adjust")
                {
                    _compare = false;
                    _canvas.Compare = false;
                }
                Render();
                if (t == "adjust") _ = UpdatePreview();
            };
            _tabs.Children.Add(b);
        }
        _side.Children.Clear();
        _histogramHost = null;
        if (Settings.Tab == "adjust") AdjustTab();
        else EditTab();
        UpdateSave();
    }

    StackPanel Section(string titleKey, params Control[] headerButtons)
    {
        var stack = new StackPanel { Spacing = 8 };
        var head = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        foreach (var b in headerButtons) buttons.Children.Add(b);
        DockPanel.SetDock(buttons, Dock.Right);
        head.Children.Add(buttons);
        head.Children.Add(new TextBlock { Text = L.Get(titleKey).ToUpperInvariant(), Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center });
        stack.Children.Add(head);
        var border = new Border { Padding = new Thickness(12), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = stack };
        border.Bind(Border.BackgroundProperty, border.GetResourceObservable("Base300_30Brush"));
        border.Bind(Border.BorderBrushProperty, border.GetResourceObservable("BaseContent5Brush"));
        _side.Children.Add(border);
        return stack;
    }

    static IconButton Tool(string icon, string tip, Action click, bool enabled = true, bool selected = false, IconButtonSize size = IconButtonSize.Medium, double rotation = 0)
    {
        var b = new IconButton { Icon = icon, Tooltip = tip, IsEnabled = enabled, IsSelected = selected, Size = size, IconRotation = rotation };
        b.Click += (_, _) => click();
        return b;
    }

    void EditTab()
    {
        bool hasTransform = _rotate != (((_file.Rotate % 360) + 360) % 360) || _flipX || _flipY;
        var transform = Section("msgbox.image_editor.transform",
            Tool("restore", L.Get("msgbox.image_editor.reset"), () =>
            {
                _rotate = ((_file.Rotate % 360) + 360) % 360;
                _flipX = _flipY = false;
                _canvas.Rotate = _rotate;
                _canvas.FlipX = _canvas.FlipY = false;
                UpdateResizeBase();
                Render();
            }, !_cropMode && hasTransform && !_cropApplied, size: IconButtonSize.Small));
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        bool free = !_cropMode && !_cropApplied;
        tools.Children.Add(Tool("rotate-left-90", L.Get("msgbox.image_editor.rotate_left"), () => RotateBy(-90), free));
        tools.Children.Add(Tool("rotate-right-90", L.Get("msgbox.image_editor.rotate_right"), () => RotateBy(90), free));
        tools.Children.Add(Tool("flip-horizontal", L.Get("msgbox.image_editor.flip_horizontal"), () => { _flipX = !_flipX; _canvas.FlipX = _flipX; Render(); }, free));
        tools.Children.Add(Tool("flip-vertical", L.Get("msgbox.image_editor.flip_vertical"), () => { _flipY = !_flipY; _canvas.FlipY = _flipY; Render(); }, free));
        transform.Children.Add(tools);

        var crop = Section("msgbox.image_editor.crop",
            Tool("restore", L.Get("msgbox.image_editor.reset"), ClearCrop, _cropMode || _cropApplied, size: IconButtonSize.Small));
        var cropRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        cropRow.Children.Add(Tool("crop", L.Get(_cropApplied ? "msgbox.image_editor.restore" : "msgbox.image_editor.crop"), () =>
        {
            if (_cropMode) ConfirmCrop();
            else StartCrop();
        }, true, _cropApplied || _cropMode));
        cropRow.Children.Add(new TextBlock { Text = L.Get(_cropApplied ? "msgbox.image_editor.crop_applied_hint" : "msgbox.image_editor.crop_hint"), FontSize = 12, Opacity = 0.4, TextWrapping = TextWrapping.Wrap, MaxWidth = 230, VerticalAlignment = VerticalAlignment.Center });
        crop.Children.Add(cropRow);
        if (_cropMode)
        {
            string[] ratios = _portrait ? ["1:1", "3:4", "2:3", "10:16", "9:16", "1:2"] : ["1:1", "4:3", "3:2", "16:10", "16:9", "2:1"];
            var shape = new ComboBox { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = new[] { L.Get("msgbox.image_editor.crop_shape_custom") }.Concat(ratios).ToList() };
            shape.SelectedIndex = Math.Clamp(Settings.CropShape, 0, 6);
            shape.SelectionChanged += (_, _) =>
            {
                if (shape.SelectedIndex < 0) return;
                Settings.CropShape = shape.SelectedIndex;
                ApplyCropShape();
            };
            var orient = Tool("crop-landscape", L.Get(_portrait ? "msgbox.image_editor.crop_shape_portrait" : "msgbox.image_editor.crop_shape_landscape"), () =>
            {
                _portrait = !_portrait;
                ApplyCropShape();
                Render();
            }, size: IconButtonSize.Small, rotation: _portrait ? 90 : 0);
            var shapeRow = new DockPanel();
            DockPanel.SetDock(orient, Dock.Right);
            shapeRow.Children.Add(orient);
            shapeRow.Children.Add(shape);
            crop.Children.Add(shapeRow);
        }

        var b = OutputBase;
        var (tw, th) = ResizeTarget;
        var resize = Section("msgbox.image_editor.resize",
            Tool("restore", L.Get("msgbox.image_editor.reset"), () => { _resizeW = _resizeH = null; _keepAspect = true; Render(); }, !_cropMode && HasResize, size: IconButtonSize.Small));
        var width = new NumericUpDown { Value = tw, Minimum = 1, Maximum = (decimal)Math.Max(1, Math.Round(b.Width)), Increment = 1, FormatString = "0", FontSize = 12, ShowButtonSpinner = false, IsEnabled = !_cropMode };
        var height = new NumericUpDown { Value = th, Minimum = 1, Maximum = (decimal)Math.Max(1, Math.Round(b.Height)), Increment = 1, FormatString = "0", FontSize = 12, ShowButtonSpinner = false, IsEnabled = !_cropMode };
        var percent = new NumericUpDown { Value = b.Width > 0 ? Math.Round((decimal)(tw / b.Width) * 1000) / 10 : 100, Minimum = 1, Maximum = 100, Increment = 1, FormatString = "0.#", FontSize = 12, ShowButtonSpinner = false, IsEnabled = !_cropMode };
        bool syncing = false;
        double aspect = b.Height > 0 ? b.Width / b.Height : 1;
        width.ValueChanged += (_, e) =>
        {
            if (syncing || e.NewValue is not { } v) return;
            syncing = true;
            _resizeW = (uint)v;
            if (_keepAspect)
            {
                _resizeH = (uint)Math.Max(1, Math.Round((double)v / aspect));
                height.Value = _resizeH;
            }
            percent.Value = Math.Round(v / (decimal)Math.Max(1, b.Width) * 1000) / 10;
            syncing = false;
        };
        height.ValueChanged += (_, e) =>
        {
            if (syncing || e.NewValue is not { } v) return;
            syncing = true;
            _resizeH = (uint)v;
            if (_keepAspect)
            {
                _resizeW = (uint)Math.Max(1, Math.Round((double)v * aspect));
                width.Value = _resizeW;
                percent.Value = Math.Round(_resizeW.Value / (decimal)Math.Max(1, b.Width) * 1000) / 10;
            }
            syncing = false;
        };
        percent.ValueChanged += (_, e) =>
        {
            if (syncing || e.NewValue is not { } v) return;
            syncing = true;
            _resizeW = (uint)Math.Max(1, Math.Round(b.Width * (double)v / 100));
            _resizeH = (uint)Math.Max(1, Math.Round(b.Height * (double)v / 100));
            width.Value = _resizeW;
            height.Value = _resizeH;
            syncing = false;
        };
        var link = Tool(_keepAspect ? "link" : "link-off", L.Get("msgbox.image_editor.keep_aspect_ratio"), () => { _keepAspect = !_keepAspect; Render(); }, !_cropMode, size: IconButtonSize.Small);
        var sizeGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,*"), RowDefinitions = new RowDefinitions("Auto,Auto"), ColumnSpacing = 8, RowSpacing = 4 };
        void Cell(Control c, int row, int col)
        {
            Grid.SetRow(c, row);
            Grid.SetColumn(c, col);
            sizeGrid.Children.Add(c);
        }
        Cell(new TextBlock { Text = L.Get("msgbox.image_editor.width"), FontSize = 12, Opacity = 0.7 }, 0, 0);
        Cell(new TextBlock { Text = L.Get("msgbox.image_editor.height"), FontSize = 12, Opacity = 0.7 }, 0, 2);
        Cell(width, 1, 0);
        link.VerticalAlignment = VerticalAlignment.Center;
        Cell(link, 1, 1);
        Cell(height, 1, 2);
        resize.Children.Add(sizeGrid);
        resize.Children.Add(new TextBlock { Text = L.Get("msgbox.image_editor.percentage"), FontSize = 12, Opacity = 0.7 });
        percent.InnerRightContent = new TextBlock { Text = "%", Opacity = 0.5, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        resize.Children.Add(percent);
    }

    void AdjustTab()
    {
        var histogram = Section("msgbox.image_editor.histogram");
        _histogramHost = new Border { MinHeight = 90 };
        histogram.Children.Add(_histogramHost);

        bool changed = !_adjust.IsNatural;
        var presets = Section("msgbox.image_editor.presets.title",
            Tool("layout-split", L.Get("msgbox.image_editor.compare_view"), () => { _compare = !_compare; _canvas.Compare = _compare; Render(); }, changed, _compare && changed, IconButtonSize.Small),
            Tool("restore", L.Get("msgbox.image_editor.reset"), () => SetAdjust(AdjustValues.Natural, "natural"), changed, size: IconButtonSize.Small));
        var grid = new UniformGrid { Columns = 3 };
        var keys = new[] { "auto" }.Concat(AdjustValues.Presets.Select(p => p.Key)).Append("custom");
        foreach (var key in keys)
        {
            var k = key;
            var tile = new StackPanel { Spacing = 2, Margin = new Thickness(3) };
            var frame = new Border { Height = 64, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(2), ClipToBounds = true, Cursor = new Cursor(StandardCursorType.Hand) };
            frame.Bind(Border.BorderBrushProperty, frame.GetResourceObservable(_preset == k ? "PrimaryBrush" : "BaseContent5Brush"));
            if (_presetThumbs.GetValueOrDefault(k) is { } thumb) frame.Child = new Image { Source = thumb, Stretch = Stretch.UniformToFill };
            else frame.Child = new Icon { Kind = "palette", Width = 16, Height = 16, Opacity = 0.1 };
            frame.PointerPressed += (_, _) => SelectPreset(k);
            tile.Children.Add(frame);
            var label = new TextBlock { Text = L.Get($"msgbox.image_editor.presets.{k}"), FontSize = 11, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            if (_preset == k) label.Bind(TextBlock.ForegroundProperty, label.GetResourceObservable("PrimaryBrush"));
            tile.Children.Add(label);
            grid.Children.Add(tile);
        }
        presets.Children.Add(grid);

        var manual = Section("msgbox.image_editor.adjustments",
            Tool("restore", L.Get("msgbox.image_editor.reset"), () => SetAdjust(AdjustValues.Natural, "natural"), changed, size: IconButtonSize.Small));
        void SliderRow(string key, int value, int min, int max, Func<int, AdjustValues> apply, Func<int, string> format)
        {
            var slider = new Slider { Minimum = min, Maximum = max, Value = value, SmallChange = 1, LargeChange = 10, TickFrequency = 1, IsSnapToTickEnabled = true };
            var text = new TextBlock { Text = format(value), FontSize = 10, FontFamily = new FontFamily("monospace"), Width = 36, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            IDisposable? debounce = null;
            slider.PropertyChanged += (_, e) =>
            {
                if (e.Property != RangeBase.ValueProperty) return;
                int v = (int)Math.Round(slider.Value);
                text.Text = format(v);
                debounce?.Dispose();
                debounce = DispatcherTimer.RunOnce(() =>
                {
                    _adjust = apply(v);
                    _preset = ResolvePreset(_adjust);
                    if (_preset == "custom") Settings.Custom = new ImageAdjustSettings
                    {
                        Brightness = _adjust.Brightness, Contrast = _adjust.Contrast, Saturation = _adjust.Saturation, Hue = _adjust.Hue, Blur = _adjust.Blur, Filter = _adjust.Filter,
                    };
                    _ = UpdatePreview();
                }, TimeSpan.FromMilliseconds(40));
            };
            slider.AddHandler(PointerReleasedEvent, (_, _) => Dispatcher.UIThread.Post(() => { _ = BuildPresetThumbs(); Render(); }), global::Avalonia.Interactivity.RoutingStrategies.Tunnel);
            var row = new DockPanel();
            DockPanel.SetDock(text, Dock.Right);
            row.Children.Add(text);
            row.Children.Add(slider);
            manual.Children.Add(new TextBlock { Text = L.Get(key), FontSize = 12, Opacity = 0.7 });
            manual.Children.Add(row);
        }
        static string Signed(int v) => v > 0 ? $"+{v}" : v.ToString();
        SliderRow("msgbox.image_editor.brightness", _adjust.Brightness, -100, 100, v => _adjust with { Brightness = v }, Signed);
        SliderRow("msgbox.image_editor.contrast", _adjust.Contrast, -100, 100, v => _adjust with { Contrast = v }, Signed);
        SliderRow("msgbox.image_editor.saturation", _adjust.Saturation, 0, 200, v => _adjust with { Saturation = v }, v => $"{v}%");
        SliderRow("msgbox.image_editor.hue_rotate", _adjust.Hue, -180, 180, v => _adjust with { Hue = v }, Signed);
        SliderRow("msgbox.image_editor.blur", _adjust.Blur, 0, 20, v => _adjust with { Blur = v }, v => v.ToString());
        _ = UpdatePreview();
    }

    // ---------------------------------------------------------------------------------
    // Save
    // ---------------------------------------------------------------------------------

    EditParams BuildParams(string destPath, string outputFormat)
    {
        var crop = _cropApplied ? _canvas.Crop : default;
        var (rw, rh) = ResizeTarget;
        bool resize = HasResize;
        return new EditParams
        {
            SourceFilePath = _file.FilePath!,
            DestFilePath = destPath,
            OutputFormat = outputFormat,
            Quality = (byte)(new[] { 90, 80, 60 }.ElementAtOrDefault(Settings.Quality) is var q and > 0 ? q : 80),
            Orientation = (int)(_file.File.EOrientation ?? 1),
            FlipHorizontal = _flipX,
            FlipVertical = _flipY,
            Rotate = _rotate,
            CropAngle = (float)_canvas.Angle,
            Crop = new CropData { X = (uint)Math.Max(0, crop.X), Y = (uint)Math.Max(0, crop.Y), Width = (uint)Math.Max(0, crop.Width), Height = (uint)Math.Max(0, crop.Height) },
            Resize = new ResizeData { Width = resize ? rw : null, Height = resize ? rh : null },
            Filter = _adjust.Filter.Length > 0 ? _adjust.Filter : null,
            Brightness = _adjust.Brightness != 0 ? _adjust.Brightness : null,
            Contrast = _adjust.Contrast != 0 ? _adjust.Contrast : null,
            Blur = _adjust.Blur > 0 ? _adjust.Blur : null,
            HueRotate = _adjust.Hue != 0 ? _adjust.Hue : null,
            Saturation = _adjust.Saturation != 100 ? _adjust.Saturation / 100f : null,
        };
    }

    async Task Save()
    {
        if (_cropMode || _processing || _file.FilePath is not { } path) return;
        string dest, format;
        if (SaveAsNew)
        {
            format = new[] { "jpg", "png", "webp" }[Math.Clamp(Settings.Format, 0, 2)];
            var folder = Fmt.FolderPath(path);
            var baseName = Path.GetFileNameWithoutExtension(_file.Name);
            int counter = 1;
            do dest = Path.Combine(folder, $"{baseName}_{counter++}.{format}");
            while (File.Exists(dest));
        }
        else
        {
            bool ok = await Services.Dialogs.Confirm(L.Get("msgbox.image_editor.overwrite"), L.Get("msgbox.image_editor.overwrite_confirm"), L.Get("msgbox.ok"), warning: true, owner: this);
            if (!ok) return;
            dest = path;
            var ext = Fmt.FileExtension(_file.Name).ToLowerInvariant();
            format = ext is "jpg" or "jpeg" or "jfif" ? "jpg" : ext;
        }
        _processing = true;
        _loading.IsVisible = true;
        UpdateSave();
        bool success;
        try { success = await ImageUtil.EditImage(BuildParams(dest, format)); }
        catch { success = false; }
        _processing = false;
        _loading.IsVisible = false;
        UpdateSave();
        if (success)
        {
            ImageLoader.Instance.Invalidate(path);
            if (dest != path) ImageLoader.Instance.Invalidate(dest);
        }
        await _vm.OnFileSaved(success, dest != path, dest, _file.File.FolderId);
        if (success) Close();
    }

    void OnKey(object? sender, KeyEventArgs e)
    {
        if (_dialogs.HasDialog) return;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (_cropMode) CancelCrop();
            else Close();
        }
        else if (e.Key == Key.Enter && _cropMode)
        {
            e.Handled = true;
            ConfirmCrop();
        }
    }
}
