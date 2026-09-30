using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Photo.Desktop.Community;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;

namespace Photo.Desktop.Views.Dialogs;

/// <summary>
/// The Share dialog (issue #33) over a <see cref="SharePlan"/>: per file, new Work or new Version; the Shooting Context
/// and Version Note; Exhibit with a live counter that blocks going over the Free Tier limit; and Posts to the Member's
/// Groups with per-Group flags. Closes with true when the Member shares.
/// </summary>
public sealed class ShareDialog : ModalDialog
{
    static Loc L => Loc.Instance;

    readonly SharePlan _plan;
    readonly TextBox _context, _note;
    readonly StackPanel _contextRow, _noteRow;
    readonly TextBlock _counter = new() { FontSize = 12, Opacity = 0.7 };
    readonly TextBlock _overLimit = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.IndianRed, IsVisible = false };
    readonly Button _share;

    public ShareDialog(SharePlan plan)
    {
        _plan = plan;
        Title = L.Get("community.share_title");
        Width = 520;

        var body = new StackPanel { Spacing = 14 };

        body.Children.Add(Section(L.Get("community.share_files"), Scroll(FileRows(), 180)));

        _context = Input(L.Get("community.share_context_placeholder"), plan.ShootingContext, v => plan.ShootingContext = v);
        _contextRow = Section(L.Get("community.share_context_label"), _context);
        _note = Input(L.Get("community.share_note_placeholder"), plan.VersionNote, v => plan.VersionNote = v);
        _noteRow = Section(L.Get("community.share_note_label"), _note);
        body.Children.Add(_contextRow);
        body.Children.Add(_noteRow);

        var exhibit = new CheckBox { Content = L.Get("community.share_exhibit"), IsChecked = plan.Exhibit, FontSize = 13 };
        exhibit.IsCheckedChanged += (_, _) =>
        {
            plan.Exhibit = exhibit.IsChecked == true;
            Refresh();
        };
        body.Children.Add(new StackPanel { Spacing = 4, Children = { exhibit, _counter, _overLimit } });

        body.Children.Add(Section(L.Get("community.share_post_to"), plan.Groups.Count == 0
            ? new TextBlock { Text = L.Get("community.share_no_groups"), FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap }
            : Scroll(GroupRows(), 160)));

        var cancel = new Button { Content = L.Get("msgbox.cancel"), Classes = { "btn" } };
        cancel.Click += (_, _) => Cancel();
        _share = new Button { Content = L.Get("community.share_ok"), Classes = { "btn", "primary" } };
        _share.Click += (_, _) => { if (_plan.CanShare) Close(true); };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 16, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0),
            Children = { cancel, _share },
        };

        var root = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        root.Children.Add(body);
        Body = root;
        Refresh();
    }

    /// <summary>One row per file: its name and "New Work" or "New Version of …".</summary>
    StackPanel FileRows()
    {
        var rows = new StackPanel { Spacing = 6 };
        var targets = new List<(string Label, Guid? Work)> { (L.Get("community.share_new_work"), null) };
        targets.AddRange(_plan.Works.Select(w => (L.T("community.share_version_of", ("work", _plan.Label(w))), (Guid?)w.Id)));

        foreach (var file in _plan.Files)
        {
            var choice = new ComboBox
            {
                ItemsSource = targets.Select(t => t.Label).ToList(),
                SelectedIndex = Math.Max(0, targets.FindIndex(t => t.Work == file.VersionOf)),
                FontSize = 12, HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            choice.SelectionChanged += (_, _) =>
            {
                file.VersionOf = targets[Math.Max(0, choice.SelectedIndex)].Work;
                Refresh();
            };
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,2*"), ColumnSpacing = 8 };
            row.Children.Add(new TextBlock { Text = file.Name, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(choice, 1);
            row.Children.Add(choice);
            rows.Children.Add(row);
        }
        return rows;
    }

    /// <summary>One checkbox per Group; ticked Groups show their Critique Request and Owner Approval flags.</summary>
    StackPanel GroupRows()
    {
        var rows = new StackPanel { Spacing = 6 };
        foreach (var post in _plan.Groups)
        {
            var critique = Flag(L.Get("community.share_critique"), post.CritiqueRequested, v => post.CritiqueRequested = v);
            var guests = Flag(L.Get("community.share_guests"), post.OwnerApproved, v => post.OwnerApproved = v);
            var flags = new StackPanel { Margin = new Thickness(24, 0, 0, 0), Spacing = 2, IsVisible = post.Selected, Children = { critique, guests } };
            var pick = new CheckBox { Content = post.Group.Name, IsChecked = post.Selected, FontSize = 13 };
            pick.IsCheckedChanged += (_, _) => flags.IsVisible = post.Selected = pick.IsChecked == true;
            rows.Children.Add(new StackPanel { Children = { pick, flags } });
        }
        return rows;
    }

    /// <summary>Shows the text fields that apply and keeps the Exhibit counter and Share button honest.</summary>
    void Refresh()
    {
        _contextRow.IsVisible = _plan.AnyNewWork;
        _noteRow.IsVisible = _plan.AnyNewVersion;
        _counter.Text = _plan.ExhibitLimit is { } limit
            ? L.T("community.share_exhibit_counter", ("count", _plan.ExhibitedAfter), ("limit", limit))
            : L.T("community.share_exhibit_counter_unlimited", ("count", _plan.ExhibitedAfter));
        _overLimit.IsVisible = _plan.OverLimit;
        if (_plan.ExhibitLimit is { } max) _overLimit.Text = L.T("community.share_over_limit", ("limit", max));
        _share.IsEnabled = _plan.CanShare;
    }

    static StackPanel Section(string label, Control content) =>
        new() { Spacing = 6, Children = { new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeight.SemiBold }, content } };

    static Border Scroll(Control content, double maxHeight) => new()
    {
        MaxHeight = maxHeight, Padding = new Thickness(6), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
        Child = new ScrollViewer { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },
    };

    static TextBox Input(string placeholder, string? text, Action<string?> changed)
    {
        var box = new TextBox
        {
            Text = text, PlaceholderText = placeholder, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            MaxLength = 2048, MinHeight = 56, MaxHeight = 120, VerticalContentAlignment = VerticalAlignment.Top,
        };
        box.TextChanged += (_, _) => changed(string.IsNullOrWhiteSpace(box.Text) ? null : box.Text);
        return box;
    }

    static CheckBox Flag(string label, bool value, Action<bool> changed)
    {
        var box = new CheckBox { Content = label, IsChecked = value, FontSize = 12 };
        box.IsCheckedChanged += (_, _) => changed(box.IsChecked == true);
        return box;
    }
}
