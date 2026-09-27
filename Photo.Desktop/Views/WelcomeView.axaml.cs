using Avalonia.Controls;
using Avalonia.Interactivity;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.Views;

public partial class WelcomeView : UserControl
{
    public WelcomeView()
    {
        InitializeComponent();
        LanguageBox.ItemsSource = Loc.Languages.Select(l => l.Name).ToList();
        LanguageBox.SelectedIndex = Math.Max(0, Array.FindIndex(Loc.Languages, l => l.Code == UiSettings.Instance.Settings.Language));
        LanguageBox.SelectionChanged += (_, _) =>
        {
            if (LanguageBox.SelectedIndex >= 0) UiSettings.Instance.Settings.Language = Loc.Languages[LanguageBox.SelectedIndex].Code;
        };
    }

    void OnAddAlbum(object? sender, RoutedEventArgs e) => AppEvents.Publish("add-album-requested");
}
