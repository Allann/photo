using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Models;
using Photo.Desktop.ViewModels;

namespace Photo.Desktop.Views.Panels;

/// <summary>Multi-select side panel (SelectionPanel.vue): selection preview and batch actions.</summary>
public sealed class SelectionPanel : Border, IDisposable
{
    static Loc L => Loc.Instance;
    const int ThumbnailLimit = 19;

    readonly ContentViewModel _vm;
    readonly StackPanel _content = new();
    global::Avalonia.Threading.DispatcherTimer? _renderTimer;

    public SelectionPanel(ContentViewModel vm)
    {
        _vm = vm;
        CornerRadius = new CornerRadius(8);
        this.Bind(BackgroundProperty, this.GetResourceObservable("Base200Brush"));
        var title = new TextBlock { Text = L.Get("toolbar.filter.select_mode"), FontSize = 13, FontWeight = FontWeight.SemiBold, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0) };
        title.Bind(TextBlock.ForegroundProperty, title.GetResourceObservable("PrimaryBrush"));
        var close = new IconButton { Icon = "close", Size = IconButtonSize.Small, Tooltip = L.Get("msgbox.close") };
        close.Click += (_, _) => _vm.SetSelectMode(false);
        var header = new DockPanel { Margin = new Thickness(8) };
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        header.Children.Add(title);
        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        root.Children.Add(new ScrollViewer { Content = _content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(8, 0, 8, 8) });
        Child = root;
        vm.PropertyChanged += OnVmChanged;
        vm.FileMetaChanged += OnMetaChanged;
        Render();
    }

    public void Dispose()
    {
        _vm.PropertyChanged -= OnVmChanged;
        _vm.FileMetaChanged -= OnMetaChanged;
        _renderTimer?.Stop();
    }

    void OnVmChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ContentViewModel.SelectionVersion) or nameof(ContentViewModel.SelectedCount)
            or nameof(ContentViewModel.SelectedSize) or nameof(ContentViewModel.FileCount))
            ScheduleRender();
    }

    void OnMetaChanged(FileItem item)
    {
        if (item.IsSelected) ScheduleRender();
    }

    /// <summary>Selection changes arrive in bursts (select all, ranges): coalesce re-renders.</summary>
    void ScheduleRender()
    {
        _renderTimer ??= new global::Avalonia.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(50), global::Avalonia.Threading.DispatcherPriority.Background, (_, _) =>
        {
            _renderTimer!.Stop();
            Render();
        });
        _renderTimer.Stop();
        _renderTimer.Start();
    }

    static Button Action(string text, string? icon, Action click, bool disabled, bool danger = false)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        if (icon is not null) content.Children.Add(new Icon { Kind = icon, Width = 14, Height = 14 });
        content.Children.Add(new TextBlock { Text = text, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        var b = new Button { Classes = { "sidebar", "compact", "action" }, Margin = new Thickness(0, 0, 4, 4), Padding = new Thickness(8, 0), Content = content, IsEnabled = !disabled };
        if (danger) b.Classes.Add("danger");
        b.Click += (_, _) => click();
        return b;
    }

    static TextBlock Caption(string text) => new() { Text = text.ToUpperInvariant(), Classes = { "caption" } };

    Control Section(Control head, params Control[] children)
    {
        var stack = new StackPanel { Spacing = 12, Margin = new Thickness(4, 12) };
        stack.Children.Add(head);
        foreach (var c in children) stack.Children.Add(c);
        var border = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = stack };
        border.Bind(Border.BorderBrushProperty, border.GetResourceObservable("BaseContent5Brush"));
        return border;
    }

    void Render()
    {
        _content.Children.Clear();
        var files = _vm.LoadedSelectedItems();
        long count = _vm.SelectedCount;
        bool none = count == 0;

        // Selection.
        var head = new DockPanel();
        var summary = new TextBlock
        {
            Text = count > 0 ? $"{L.T("toolbar.filter.select_count", ("count", Fmt.Number(count)))} ({Fmt.FileSize(_vm.SelectedSize)})" : "",
            FontSize = 10, FontWeight = FontWeight.SemiBold, Opacity = 0.3, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        DockPanel.SetDock(summary, Dock.Right);
        head.Children.Add(summary);
        head.Children.Add(Caption(L.Get("info_panel.select_title")));
        var selectButtons = new WrapPanel();
        selectButtons.Children.Add(Action(L.Get("menu.select.all"), "checkbox-checked", () => _ = _vm.SelectAll(), _vm.FileCount == 0));
        selectButtons.Children.Add(Action(L.Get("menu.select.none"), "checkbox-unchecked", _vm.SelectNone, none));
        selectButtons.Children.Add(Action(L.Get("menu.select.invert"), null, () => _ = _vm.InvertSelection(), none));

        Control preview;
        if (files.Count > 0)
        {
            var grid = new WrapPanel { ItemWidth = 84, ItemHeight = 84 };
            foreach (var file in files.Take(ThumbnailLimit))
            {
                var item = file;
                var tile = new Border { Margin = new Thickness(2), CornerRadius = new CornerRadius(8), ClipToBounds = true, BorderThickness = new Thickness(1), Cursor = new Cursor(StandardCursorType.Hand) };
                tile.Bind(Border.BorderBrushProperty, tile.GetResourceObservable("BaseContent5Brush"));
                tile.Bind(Border.BackgroundProperty, tile.GetResourceObservable("BaseContent5Brush"));
                var panel = new Panel();
                if (item.Thumbnail is { } thumb)
                    panel.Children.Add(new Image { Source = thumb, Stretch = Stretch.UniformToFill, RenderTransformOrigin = RelativePoint.Center, RenderTransform = item.Rotate % 360 != 0 ? new RotateTransform(item.Rotate) : null });
                var hover = new Border { IsVisible = false, Child = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = L.Get("info_panel.deselect"), FontSize = 11 } } };
                ((Border)hover.Child).Bind(Border.BackgroundProperty, hover.GetResourceObservable("PrimaryBrush"));
                ((TextBlock)((Border)hover.Child).Child!).Bind(TextBlock.ForegroundProperty, hover.GetResourceObservable("PrimaryContentBrush"));
                panel.Children.Add(hover);
                tile.Child = panel;
                ToolTip.SetTip(tile, item.Name);
                tile.PointerEntered += (_, _) => hover.IsVisible = true;
                tile.PointerExited += (_, _) => hover.IsVisible = false;
                tile.PointerPressed += (_, _) => _vm.UnselectFile(item.Id);
                grid.Children.Add(tile);
            }
            long hidden = Math.Max(0, count - Math.Min(files.Count, ThumbnailLimit));
            if (hidden > 0)
            {
                var extra = new Border { Margin = new Thickness(2), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = new TextBlock { Text = $"+{Fmt.Number(hidden)}", FontSize = 12, FontWeight = FontWeight.SemiBold, Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                extra.Bind(Border.BorderBrushProperty, extra.GetResourceObservable("BaseContent20Brush"));
                grid.Children.Add(extra);
            }
            preview = grid;
        }
        else
        {
            preview = new TextBlock { Text = L.Get("info_panel.select_hint"), FontSize = 13, Opacity = 0.3, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 24), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        }
        _content.Children.Add(Section(head, selectButtons, preview));

        // Organize.
        bool? favorite = files.Count == 0 ? false : files.All(f => f.File.IsFavorite == true) ? true : files.All(f => f.File.IsFavorite != true) ? false : null;
        int? rating = files.Count == 0 ? 0 : files.Select(f => f.File.Rating ?? 0).Distinct().Count() == 1 ? files[0].File.Rating ?? 0 : null;
        int? culling = files.Count == 0 ? 0 : files.Select(f => f.File.CullingFlag ?? 0).Distinct().Count() == 1 ? files[0].File.CullingFlag ?? 0 : null;
        var marks = new FavoriteRatingControl();
        marks.Set(favorite, rating, culling, none);
        marks.FavoriteClicked += value => { _ = SetFavorites(value); };
        marks.RatingClicked += r => { _ = _vm.SetRating(r); };
        marks.CullingClicked += c => { _ = _vm.SetCulling(c); };
        var rotates = files.Select(f => ((f.Rotate % 360) + 360) % 360).Distinct().ToList();
        var rotateLabel = L.Get("menu.meta.rotate") + (rotates.Count == 1 && rotates[0] != 0 ? $" ({rotates[0]}°)" : "");
        var organize = new WrapPanel();
        organize.Children.Add(Action(L.Get("menu.meta.tag"), "tag", () => _ = _vm.EditTags(), none));
        organize.Children.Add(Action(L.Get("menu.meta.collection"), "bookmark", () => _ = _vm.AddToCollection(), none));
        organize.Children.Add(Action(L.Get("menu.meta.comment"), "comment", () => _ = _vm.EditComment(), none));
        organize.Children.Add(Action(rotateLabel, "rotate-right", () => _ = _vm.Rotate(90), none));
        _content.Children.Add(Section(Caption(L.Get("info_panel.organize")), marks, organize));

        // File actions.
        var actions = new WrapPanel();
        actions.Children.Add(Action(L.Get("menu.file.move_within_library"), "file-arrow-right", () => _ = _vm.MoveWithinLibrary(), none));
        actions.Children.Add(Action(L.Get("menu.file.move_to_folder"), null, () => _ = _vm.MoveToFolder(), none));
        actions.Children.Add(Action(L.Get("menu.file.copy_to_folder"), null, () => _ = _vm.CopyToFolder(), none));
        actions.Children.Add(Action(L.Get("menu.file.delete"), "trash", () => _ = _vm.Trash(), none, danger: true));
        _content.Children.Add(Section(Caption(L.Get("info_panel.file_actions")), actions));

        // More actions (mirrors the multi-select context menu).
        var more = new WrapPanel();
        foreach (var spec in FileMenu.Selection(_vm))
        {
            if (spec.IsSeparator || spec.Hidden || spec.Action is null || spec.Children is not null) continue;
            more.Children.Add(Action(spec.Label, spec.Icon, spec.Action, none || spec.Disabled));
        }
        if (_vm.Query.Source == QuerySource.Collection)
            more.Children.Add(Action(L.Get("menu.file.remove_from_collection"), "bookmark-off", () => _ = _vm.RemoveSelectedFromCollection(), none));
        if (more.Children.Count > 0) _content.Children.Add(Section(Caption(L.Get("info_panel.more_actions")), more));
    }

    async Task SetFavorites(bool value)
    {
        var items = await _vm.SelectedItemsForAction();
        if (items is { Count: > 0 }) await _vm.SetFavorites(items, value);
    }
}
