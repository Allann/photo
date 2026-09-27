using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.Views.Dialogs;

/// <summary>Choose external image / video apps and the default for each (ExternalAppsDialog.vue).</summary>
public sealed class ExternalAppsDialog : ModalDialog
{
    static Loc L => Loc.Instance;
    const int MaxApps = 5;
    readonly StackPanel _content = new() { Spacing = 16 };

    public ExternalAppsDialog()
    {
        Title = L.Get("settings.advanced.manage_external_apps");
        Width = 480;
        var close = new Button { Classes = { "btn", "primary" }, Content = L.Get("msgbox.close"), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        close.Click += (_, _) => Close(null);
        var root = new StackPanel();
        root.Children.Add(_content);
        root.Children.Add(close);
        Body = root;
        Render();
    }

    static ExternalAppsSettings Current => UiSettings.Instance.Settings.ExternalApps;

    static ExternalAppGroup Group(ExternalAppsSettings s, string kind) => kind == "video" ? s.Video : s.Image;

    /// <summary>ExternalAppsSettings is a plain object: replace it so the change is noticed and saved.</summary>
    static void Update(Action<ExternalAppsSettings> change)
    {
        var copy = new ExternalAppsSettings
        {
            Image = new ExternalAppGroup { DefaultId = Current.Image.DefaultId, Apps = Current.Image.Apps.ToList() },
            Video = new ExternalAppGroup { DefaultId = Current.Video.DefaultId, Apps = Current.Video.Apps.ToList() },
        };
        change(copy);
        UiSettings.Instance.SetExternalApps(copy);
    }

    void Render()
    {
        _content.Children.Clear();
        foreach (var kind in new[] { "image", "video" })
        {
            var group = Group(Current, kind);
            var section = new StackPanel { Spacing = 8 };
            var add = new IconButton { Icon = "plus", Size = IconButtonSize.Small, Tooltip = L.Get("settings.advanced.choose_app"), IsEnabled = group.Apps.Count < MaxApps };
            add.Click += async (_, _) => await AddApp(kind);
            var head = new DockPanel();
            DockPanel.SetDock(add, Dock.Right);
            head.Children.Add(add);
            head.Children.Add(new TextBlock
            {
                Text = L.Get(kind == "image" ? "settings.advanced.external_image_editor" : "settings.advanced.external_video_app").ToUpperInvariant(),
                Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center,
            });
            section.Children.Add(head);

            var box = new Border { Padding = new Thickness(4), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
            box.Bind(Border.BackgroundProperty, box.GetResourceObservable("Base100_30Brush"));
            box.Bind(Border.BorderBrushProperty, box.GetResourceObservable("BaseContent5Brush"));
            if (group.Apps.Count == 0)
            {
                box.Child = new TextBlock { Text = L.Get("settings.advanced.external_app_not_selected"), FontSize = 12, Opacity = 0.3, Margin = new Thickness(8, 8) };
            }
            else
            {
                var list = new StackPanel { Spacing = 2 };
                foreach (var app in group.Apps)
                {
                    var a = app;
                    var radio = new RadioButton { GroupName = $"external-app-{kind}", IsChecked = group.DefaultId == app.Id, Content = new TextBlock { Text = L.Get("settings.advanced.default_app"), FontSize = 12, Opacity = 0.5 } };
                    radio.IsCheckedChanged += (_, _) =>
                    {
                        if (radio.IsChecked == true) Update(s => Group(s, kind).DefaultId = a.Id);
                    };
                    var remove = new IconButton { Icon = "trash", Size = IconButtonSize.Small, Tooltip = L.Get("settings.advanced.clear_app") };
                    remove.Click += (_, _) =>
                    {
                        Update(s =>
                        {
                            var g = Group(s, kind);
                            g.Apps = g.Apps.Where(x => x.Id != a.Id).ToList();
                            if (g.DefaultId == a.Id) g.DefaultId = g.Apps.FirstOrDefault()?.Id;
                        });
                        Render();
                    };
                    var row = new DockPanel { Margin = new Thickness(8, 2) };
                    var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
                    right.Children.Add(radio);
                    right.Children.Add(remove);
                    DockPanel.SetDock(right, Dock.Right);
                    row.Children.Add(right);
                    var name = new TextBlock { Text = string.IsNullOrEmpty(app.Name) ? app.Path : app.Name, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                    ToolTip.SetTip(name, app.Path);
                    row.Children.Add(name);
                    list.Children.Add(row);
                }
                box.Child = list;
            }
            section.Children.Add(box);
            _content.Children.Add(section);
        }
    }

    async Task AddApp(string kind)
    {
        var path = await Services.Dialogs.PickFile(L.Get(kind == "image" ? "settings.advanced.external_image_editor" : "settings.advanced.external_video_app"));
        if (path is null) return;
        string name = "";
        try { name = await Task.Run(() => Utils.GetExternalAppDisplayName(path)); } catch { }
        Update(s =>
        {
            var g = Group(s, kind);
            if (g.Apps.Count >= MaxApps || g.Apps.Any(a => a.Path == path)) return;
            var app = new ExternalApp { Id = $"{kind}:{path}", Name = name, Path = path };
            g.Apps = [.. g.Apps, app];
            g.DefaultId ??= app.Id;
        });
        Render();
    }
}
