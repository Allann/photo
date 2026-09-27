using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Media;
using Photo.Desktop.Services;

namespace Photo.Desktop.Infrastructure;

/// <summary>
/// Applies app-wide window preferences: the font size setting scales the whole UI (the web app scaled
/// the root font size), and "show button tips" turns tooltips on or off.
/// </summary>
public static class WindowSetup
{
    public static void Apply(Window window)
    {
        if (window.Content is Control content and not LayoutTransformControl)
        {
            window.Content = null;
            window.Content = new LayoutTransformControl { Child = content };
        }
        void Update()
        {
            var s = UiSettings.Instance.Settings;
            double scale = UiSettings.ScaleValues.Contains(s.Scale) ? s.Scale : 1;
            if (window.Content is LayoutTransformControl ltc)
                ltc.LayoutTransform = Math.Abs(scale - 1) < 0.001 ? null : new ScaleTransform(scale, scale);
            ToolTip.SetServiceEnabled(window, s.ShowToolTip);
        }
        void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(GeneralSettings.Scale) or nameof(GeneralSettings.ShowToolTip)) Update();
        }
        UiSettings.Instance.Settings.PropertyChanged += OnChanged;
        window.Closed += (_, _) => UiSettings.Instance.Settings.PropertyChanged -= OnChanged;
        Update();
    }
}
