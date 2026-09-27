using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using LibVLCSharp.Shared;
using VlcMedia = LibVLCSharp.Shared.Media;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.Controls;

/// <summary>
/// Video playback (Video.vue) via LibVLC. Frames are decoded into memory and shown through a
/// <see cref="WriteableBitmap"/>, so the player composes like any other control (overlays, rotation, clipping).
/// </summary>
public sealed class VideoPlayer : Grid, IDisposable
{
    static LibVLC? _libVlc;
    static readonly object InitLock = new();

    static LibVLC? Vlc
    {
        get
        {
            lock (InitLock)
            {
                if (_libVlc is not null) return _libVlc;
                try
                {
                    LibVLCSharp.Shared.Core.Initialize();
                    _libVlc = new LibVLC("--quiet", "--no-video-title-show");
                }
                catch (Exception e) { Log.Error($"LibVLC unavailable: {e.Message}"); }
                return _libVlc;
            }
        }
    }

    readonly VideoSurface _surface = new();
    readonly Border _controls;
    readonly IconButton _playButton = new() { Icon = "play", Size = IconButtonSize.Small };
    readonly Slider _seek = new() { Minimum = 0, Maximum = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) };
    readonly TextBlock _time = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("monospace") };
    readonly IconButton _muteButton = new() { Icon = "musical", Size = IconButtonSize.Small };
    readonly Slider _volume = new() { Minimum = 0, Maximum = 100, Width = 80, VerticalAlignment = VerticalAlignment.Center };
    readonly Border _playOverlay;
    readonly StackPanel _error;
    readonly TextBlock _errorText = new() { FontSize = 13, Opacity = 0.5, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 420 };
    MediaPlayer? _player;
    VlcMedia? _media;
    string? _path;
    bool _seeking, _ended, _disposed;
    DispatcherTimer? _hideTimer;

    // Frame buffers shared with the decoder thread.
    readonly object _frameLock = new();
    IntPtr _buffer;
    uint _width, _height, _pitch;
    int _frameVersion, _shownVersion;

    /// <summary>Playback reached the end (slideshow advances).</summary>
    public event Action? Ended;

    public VideoPlayer()
    {
        ClipToBounds = true;
        Children.Add(_surface);

        _playOverlay = new Border
        {
            Width = 64, Height = 64, CornerRadius = new CornerRadius(32), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = new Icon { Kind = "video-play", Width = 32, Height = 32 }, Cursor = new Cursor(StandardCursorType.Hand), IsVisible = false,
        };
        _playOverlay.Bind(Border.BackgroundProperty, _playOverlay.GetResourceObservable("Base100_70Brush"));
        _playOverlay.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            TogglePlay();
        };
        Children.Add(_playOverlay);

        _error = new StackPanel { Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
        _error.Children.Add(new Icon { Kind = "video-slash", Width = 40, Height = 40, Opacity = 0.3 });
        _error.Children.Add(_errorText);
        Children.Add(_error);

        _playButton.Click += (_, _) => TogglePlay();
        _muteButton.Click += (_, _) =>
        {
            UiSettings.Instance.Video.Muted = !UiSettings.Instance.Video.Muted;
            ApplyVolume();
        };
        _volume.Value = UiSettings.Instance.Video.Volume * 100;
        _volume.PropertyChanged += (_, e) =>
        {
            if (e.Property != global::Avalonia.Controls.Primitives.RangeBase.ValueProperty) return;
            UiSettings.Instance.Video.Volume = _volume.Value / 100;
            if (_volume.Value > 0) UiSettings.Instance.Video.Muted = false;
            ApplyVolume();
        };
        _seek.AddHandler(PointerPressedEvent, (_, _) => _seeking = true, global::Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _seek.AddHandler(PointerReleasedEvent, (_, _) =>
        {
            _seeking = false;
            if (_player is not null) _player.Position = (float)_seek.Value;
        }, global::Avalonia.Interactivity.RoutingStrategies.Tunnel);

        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto,Auto"), Margin = new Thickness(8, 0) };
        bar.Children.Add(_playButton);
        Grid.SetColumn(_time, 1);
        bar.Children.Add(_time);
        Grid.SetColumn(_seek, 2);
        bar.Children.Add(_seek);
        Grid.SetColumn(_muteButton, 3);
        bar.Children.Add(_muteButton);
        Grid.SetColumn(_volume, 4);
        bar.Children.Add(_volume);
        _controls = new Border { Height = 40, VerticalAlignment = VerticalAlignment.Bottom, Child = bar, Margin = new Thickness(16, 0, 16, 12), CornerRadius = new CornerRadius(8) };
        _controls.Bind(Border.BackgroundProperty, _controls.GetResourceObservable("Base100_70Brush"));
        Children.Add(_controls);
        PointerMoved += (_, _) => ShowControls();
        PointerExited += (_, _) => HideControlsSoon();
        _surface.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(_surface).Properties.IsLeftButtonPressed && e.ClickCount == 1) TogglePlay();
        };
        ApplyVolume();
        new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => UpdateProgress()).Start();
    }

    public bool ShowControlBar { get; set; } = true;
    /// <summary>Slideshows advance on end instead of looping.</summary>
    public bool IsSlideShowHost { get; set; }
    public bool IsPlaying => _player?.IsPlaying == true;

    public int Rotate
    {
        get => _surface.Rotate;
        set => _surface.Rotate = value;
    }

    public bool ZoomFit
    {
        get => _surface.ZoomFit;
        set => _surface.ZoomFit = value;
    }

    /// <summary>Open a file; <paramref name="autoPlay"/> starts playback immediately.</summary>
    public void Open(string? path, bool autoPlay = true)
    {
        if (path == _path) return;
        Stop();
        _path = path;
        _error.IsVisible = false;
        if (string.IsNullOrEmpty(path)) return;
        var vlc = Vlc;
        if (vlc is null)
        {
            ShowError(Loc.Instance.Get("video.errors.external_player_recommended"));
            return;
        }
        _player = new MediaPlayer(vlc) { EnableHardwareDecoding = true };
        _player.SetVideoFormatCallbacks(OnFormat, OnCleanup);
        _player.SetVideoCallbacks(OnLock, null, OnDisplay);
        _player.EndReached += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (_muteOverride || UiSettings.Instance.Settings.LoopVideo && !IsSlideShowHost)
            {
                // Looping: restart from the beginning (LibVLC cannot restart from inside its own callback).
                var p = _player;
                Task.Run(() => { p?.Stop(); p?.Play(); });
                return;
            }
            _ended = true;
            UpdateState();
            Ended?.Invoke();
        });
        _player.EncounteredError += (_, _) => Dispatcher.UIThread.Post(() => ShowError(Loc.Instance.Get("video.errors.external_player_recommended")));
        _player.Playing += (_, _) => Dispatcher.UIThread.Post(UpdateState);
        _player.Paused += (_, _) => Dispatcher.UIThread.Post(UpdateState);
        _media = new VlcMedia(vlc, new Uri(path));
        ApplyVolume();
        if (autoPlay) _player.Play(_media);
        else
        {
            _player.Media = _media;
            _player.Play();
            // Show the first frame, then pause.
            DispatcherTimer.RunOnce(() => _player?.SetPause(true), TimeSpan.FromMilliseconds(150));
        }
        UpdateState();
    }

    /// <summary>Muted, looping playback without controls (grid hover preview).</summary>
    public void OpenMuted(string path)
    {
        ShowControlBar = false;
        _muteOverride = true;
        Open(path, autoPlay: true);
        _playOverlay.IsVisible = false;
    }

    bool _muteOverride;

    void ShowError(string message)
    {
        _errorText.Text = message;
        _error.IsVisible = true;
        _playOverlay.IsVisible = false;
    }

    public void TogglePlay()
    {
        if (_player is null) return;
        if (_ended)
        {
            _ended = false;
            _player.Stop();
            _player.Play();
        }
        else if (_player.IsPlaying) _player.Pause();
        else _player.Play();
        UpdateState();
    }

    void ApplyVolume()
    {
        var s = UiSettings.Instance.Video;
        _muteButton.Icon = s.Muted || s.Volume <= 0 ? "video-slash" : "musical";
        _muteButton.IsSelected = s.Muted;
        if (_player is null) return;
        _player.Mute = s.Muted || _muteOverride;
        _player.Volume = (int)Math.Round(Math.Clamp(s.Volume, 0, 1) * 100);
    }

    void UpdateState()
    {
        bool playing = _player?.IsPlaying == true;
        _playButton.Icon = playing ? "pause" : _ended ? "video-replay" : "play";
        _playOverlay.IsVisible = !playing && !_error.IsVisible && _player is not null;
        ((Icon)_playOverlay.Child!).Kind = _ended ? "video-replay" : "video-play";
        _controls.IsVisible = ShowControlBar;
    }

    void UpdateProgress()
    {
        if (_player is null || _disposed) return;
        long length = _player.Length, time = _player.Time;
        if (!_seeking) _seek.Value = Math.Clamp(_player.Position, 0, 1);
        _time.Text = length > 0 ? $"{Fmt.Duration(TimeSpan.FromMilliseconds(Math.Max(0, time)))} / {Fmt.Duration(TimeSpan.FromMilliseconds(length))}" : "";
        lock (_frameLock)
        {
            if (_frameVersion == _shownVersion) return;
        }
        _surface.InvalidateVisual();
    }

    void ShowControls()
    {
        if (!ShowControlBar) return;
        _controls.Opacity = 1;
        HideControlsSoon();
    }

    void HideControlsSoon()
    {
        _hideTimer?.Stop();
        _hideTimer = new DispatcherTimer(TimeSpan.FromSeconds(2.5), DispatcherPriority.Background, (_, _) =>
        {
            _hideTimer?.Stop();
            if (IsPlaying && !_controls.IsPointerOver) _controls.Opacity = 0;
        });
        _hideTimer.Start();
    }

    public void Stop()
    {
        var player = _player;
        var media = _media;
        _player = null;
        _media = null;
        _ended = false;
        if (player is not null)
        {
            // Stopping blocks until the decoder threads exit: do it off the UI thread.
            Task.Run(() =>
            {
                try
                {
                    player.Stop();
                    player.Dispose();
                    media?.Dispose();
                }
                catch { }
            });
        }
        _surface.Clear();
        UpdateState();
    }

    public void Dispose()
    {
        _disposed = true;
        Stop();
        _hideTimer?.Stop();
    }

    // ---- LibVLC callbacks (decoder thread) --------------------------------------------------

    uint OnFormat(ref IntPtr opaque, IntPtr chroma, ref uint width, ref uint height, ref uint pitches, ref uint lines)
    {
        var fourcc = "RV32"u8.ToArray();
        Marshal.Copy(fourcc, 0, chroma, 4);
        lock (_frameLock)
        {
            if (_buffer != IntPtr.Zero) Marshal.FreeHGlobal(_buffer);
            _width = width;
            _height = height;
            _pitch = width * 4;
            pitches = _pitch;
            lines = height;
            _buffer = Marshal.AllocHGlobal((int)(_pitch * height));
        }
        uint w = width, h = height;
        Dispatcher.UIThread.Post(() => _surface.SetFrameSize((int)w, (int)h));
        return 1;
    }

    void OnCleanup(ref IntPtr opaque)
    {
        lock (_frameLock)
        {
            if (_buffer != IntPtr.Zero) Marshal.FreeHGlobal(_buffer);
            _buffer = IntPtr.Zero;
        }
    }

    IntPtr OnLock(IntPtr opaque, IntPtr planes)
    {
        Monitor.Enter(_frameLock);
        Marshal.WriteIntPtr(planes, _buffer);
        return IntPtr.Zero;
    }

    void OnDisplay(IntPtr opaque, IntPtr picture)
    {
        _frameVersion++;
        Monitor.Exit(_frameLock);
        Dispatcher.UIThread.Post(CopyFrame, DispatcherPriority.Render);
    }

    void CopyFrame()
    {
        lock (_frameLock)
        {
            if (_buffer == IntPtr.Zero || _frameVersion == _shownVersion) return;
            _shownVersion = _frameVersion;
            _surface.CopyFrom(_buffer, (int)_width, (int)_height, (int)_pitch);
        }
    }

    /// <summary>Draws the current frame fitted (or 1:1) and rotated.</summary>
    sealed class VideoSurface : Control
    {
        WriteableBitmap? _bitmap;
        int _rotate;
        bool _zoomFit = true;

        public VideoSurface() => Background = Brushes.Transparent;

        public IBrush? Background { get; set; }

        public int Rotate
        {
            get => _rotate;
            set
            {
                _rotate = value;
                InvalidateVisual();
            }
        }

        public bool ZoomFit
        {
            get => _zoomFit;
            set
            {
                _zoomFit = value;
                InvalidateVisual();
            }
        }

        public void SetFrameSize(int width, int height)
        {
            if (_bitmap is { } b && b.PixelSize.Width == width && b.PixelSize.Height == height) return;
            _bitmap = width > 0 && height > 0 ? new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque) : null;
        }

        public void Clear()
        {
            _bitmap = null;
            InvalidateVisual();
        }

        public unsafe void CopyFrom(IntPtr source, int width, int height, int pitch)
        {
            SetFrameSize(width, height);
            if (_bitmap is null) return;
            using (var fb = _bitmap.Lock())
            {
                int rowBytes = Math.Min(pitch, fb.RowBytes);
                for (int y = 0; y < height && y < fb.Size.Height; y++)
                    Buffer.MemoryCopy((byte*)source + (long)y * pitch, (byte*)fb.Address + (long)y * fb.RowBytes, fb.RowBytes, rowBytes);
            }
            InvalidateVisual();
        }

        public override void Render(DrawingContext ctx)
        {
            ctx.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
            if (_bitmap is null) return;
            var size = _bitmap.Size;
            bool swapped = ((_rotate % 180) + 180) % 180 == 90;
            double w = swapped ? size.Height : size.Width, h = swapped ? size.Width : size.Height;
            double scale = _zoomFit ? Math.Min(Bounds.Width / w, Bounds.Height / h) : 1 / (TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
            var m = Matrix.CreateRotation(Math.PI * _rotate / 180) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(Bounds.Width / 2, Bounds.Height / 2);
            using (ctx.PushTransform(m))
                ctx.DrawImage(_bitmap, new Rect(size), new Rect(-size.Width / 2, -size.Height / 2, size.Width, size.Height));
        }
    }
}
