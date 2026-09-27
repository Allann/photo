using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.Views.Dialogs;

/// <summary>Create / edit a rule-based smart album (SmartAlbumEdit.vue). Returns a <see cref="CustomSmartAlbumState"/>.</summary>
public sealed class SmartAlbumEditDialog : ModalDialog
{
    static Loc L => Loc.Instance;
    const int MaxRules = 20;
    const double SizeScale = 1_000_000;

    sealed class Rule
    {
        public string Id = Guid.NewGuid().ToString();
        public string Field = "date_taken";
        public string Operator = "is";
        /// <summary>Value in editor units (size in MB).</summary>
        public JsonNode? Value;
    }

    sealed record Option(JsonNode Value, string Label)
    {
        public override string ToString() => Label;
    }

    readonly CustomSmartAlbumState? _album;
    readonly TextBox _name = new() { MaxLength = 255, FontWeight = FontWeight.SemiBold };
    readonly TextBox _description = new() { MaxLength = 1024, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 56, MaxHeight = 120, IsVisible = false };
    readonly IconButton _showDescription = new() { Icon = "edit", Size = IconButtonSize.Small, HorizontalAlignment = HorizontalAlignment.Left };
    readonly ComboBox _sort = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly ComboBox _order = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly ComboBox _group = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly Button _matchAll = new(), _matchAny = new();
    readonly StackPanel _ruleList = new();
    readonly ScrollViewer _ruleScroll;
    readonly Button _addRule = new() { Classes = { "btn" } };
    readonly TextBlock _rulesCount = new() { FontSize = 12, Opacity = 0.3, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _validation = new() { FontSize = 12, Margin = new Thickness(0, 12, 0, 0) };
    readonly Button _ok = new() { Classes = { "btn", "primary" } };
    readonly List<Rule> _rules = [];
    readonly List<(int Value, string Label)> _groupOptions;
    string _match;
    int _groupType;

    List<Option> _tags = [], _persons = [], _albums = [], _collections = [], _cameras = [], _lenses = [], _locations = [], _extensions = [];

    public SmartAlbumEditDialog(CustomSmartAlbumState? album)
    {
        _album = album;
        Title = L.Get(album is null ? "album.smart_edit.title_add" : "album.smart_edit.title_edit");
        Width = 620;
        var search = UiSettings.Instance.Search;
        _match = album?.Query.Match == "any" ? "any" : "all";
        _groupType = (int)(album?.Group.Type ?? search.GroupBy);

        _name.Text = album?.Name ?? "";
        _name.PlaceholderText = L.Get("album.smart_edit.validation_name");
        _name.TextChanged += (_, _) => Validate();
        _description.Text = album?.Description ?? "";
        if (_description.Text.Trim().Length > 0) ShowDescription(false);
        _showDescription.Tooltip = L.Get("album.smart_edit.description");
        _showDescription.Click += (_, _) => ShowDescription(true);

        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("92,*"), RowDefinitions = new RowDefinitions("Auto,Auto"), RowSpacing = 12, ColumnSpacing = 16 };
        header.Children.Add(Caption(L.Get("album.smart_edit.name")));
        Grid.SetColumn(_name, 1);
        header.Children.Add(_name);
        var descCaption = Caption(L.Get("album.smart_edit.description"));
        Grid.SetRow(descCaption, 1);
        header.Children.Add(descCaption);
        var descCell = new Panel();
        descCell.Children.Add(_description);
        descCell.Children.Add(_showDescription);
        Grid.SetRow(descCell, 1);
        Grid.SetColumn(descCell, 1);
        header.Children.Add(descCell);

        // Sort / order / group.
        var sortLabels = L.Array("toolbar.filter.sort_type_options");
        string[] sortFallback = ["Taken Date", "Created Date", "Modified Date", "Name", "Size", "Dimension", "Duration", "Random"];
        _sort.ItemsSource = sortFallback.Select((f, i) => i < sortLabels.Count && sortLabels[i].Length > 0 ? sortLabels[i] : f).ToList();
        _sort.SelectedIndex = Math.Clamp((int)(album?.Sort.Type ?? search.SortType), 0, sortFallback.Length - 1);
        var orderLabels = L.Array("toolbar.filter.sort_order_options");
        _order.ItemsSource = new[] { "Ascending", "Descending" }.Select((f, i) => i < orderLabels.Count && orderLabels[i].Length > 0 ? orderLabels[i] : f).ToList();
        _order.SelectedIndex = Math.Clamp((int)(album?.Sort.Order ?? search.SortOrder), 0, 1);
        var groupLabels = L.Array("toolbar.filter.group_type_options");
        _groupOptions = new[] { GroupBy.None, GroupBy.Folder, GroupBy.Day, GroupBy.Month, GroupBy.Year, GroupBy.FileType, GroupBy.Culling, GroupBy.Rating, GroupBy.Camera, GroupBy.Lens, GroupBy.Location }
            .Where(v => v < groupLabels.Count && groupLabels[v].Length > 0)
            .Select(v => (v, groupLabels[v])).ToList();
        _group.ItemsSource = _groupOptions.Select(o => o.Label).ToList();
        _sort.SelectionChanged += (_, _) => SyncSort();
        _group.SelectionChanged += (_, _) =>
        {
            if (!IsRandomSort && _group.SelectedIndex >= 0) _groupType = _groupOptions[_group.SelectedIndex].Value;
        };
        SyncSort();

        var sortGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*"), ColumnSpacing = 8 };
        AddLabeled(sortGrid, 0, L.Get("album.smart_edit.sort"), _sort);
        AddLabeled(sortGrid, 1, L.Get("album.smart_edit.order"), _order);
        AddLabeled(sortGrid, 2, L.Get("album.smart_edit.group"), _group);

        // Rules.
        _matchAll.Content = L.Get("album.smart_edit.match_all");
        _matchAny.Content = L.Get("album.smart_edit.match_any");
        foreach (var b in new[] { _matchAll, _matchAny })
        {
            b.Classes.Add("btn");
            b.Classes.Add("ghost");
            b.FontSize = 11;
            b.Padding = new Thickness(10, 2);
            b.MinHeight = 24;
        }
        _matchAll.Click += (_, _) => SetMatch("all");
        _matchAny.Click += (_, _) => SetMatch("any");
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, HorizontalAlignment = HorizontalAlignment.Right };
        tabs.Children.Add(_matchAll);
        tabs.Children.Add(_matchAny);
        var matchRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(tabs, Dock.Right);
        matchRow.Children.Add(tabs);
        matchRow.Children.Add(Caption(L.Get("album.smart_edit.match")));

        _ruleScroll = new ScrollViewer { Content = _ruleList, Padding = new Thickness(0, 0, 4, 0) };
        _addRule.Content = WithIcon("plus", L.Get("album.smart_edit.add_rule"));
        _addRule.Click += (_, _) => AddRule();
        var footer = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(_rulesCount, Dock.Right);
        footer.Children.Add(_rulesCount);
        footer.Children.Add(_addRule);
        var footerBorder = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = footer, Margin = new Thickness(0, 8, 0, 0) };
        footerBorder.Bind(Border.BorderBrushProperty, footerBorder.GetResourceObservable("BaseContent5Brush"));
        var rulesBody = new StackPanel();
        rulesBody.Children.Add(matchRow);
        rulesBody.Children.Add(_ruleScroll);
        rulesBody.Children.Add(footerBorder);

        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(header);
        content.Children.Add(Section(sortGrid));
        content.Children.Add(Section(rulesBody));

        _validation.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("WarningBrush"));
        var cancel = new Button { Content = L.Get("msgbox.cancel"), Classes = { "btn" } };
        cancel.Click += (_, _) => Cancel();
        _ok.Content = L.Get("msgbox.ok");
        _ok.Click += (_, _) => Confirm();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(_ok);

        var root = new StackPanel();
        root.Children.Add(new ScrollViewer { Content = content, MaxHeight = 560 });
        root.Children.Add(_validation);
        root.Children.Add(buttons);
        Body = root;

        SetMatch(_match);
        _ = Init();
    }

    static TextBlock Caption(string text) => new()
    {
        Text = text.ToUpperInvariant(), FontSize = 10, FontWeight = FontWeight.Bold, LetterSpacing = 1.5, Opacity = 0.3,
        VerticalAlignment = VerticalAlignment.Center, MinHeight = 16,
    };

    static void AddLabeled(Grid grid, int column, string label, Control control)
    {
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(Caption(label));
        stack.Children.Add(control);
        Grid.SetColumn(stack, column);
        grid.Children.Add(stack);
    }

    Border Section(Control body)
    {
        var border = new Border { Padding = new Thickness(12), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = body };
        border.Bind(Border.BackgroundProperty, border.GetResourceObservable("Base300_30Brush"));
        border.Bind(Border.BorderBrushProperty, border.GetResourceObservable("BaseContent10Brush"));
        return border;
    }

    static StackPanel WithIcon(string icon, string text)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        s.Children.Add(new Icon { Kind = icon, Width = 16, Height = 16 });
        s.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return s;
    }

    void ShowDescription(bool focus)
    {
        _description.IsVisible = true;
        _showDescription.IsVisible = false;
        if (focus) _description.Focus();
    }

    bool IsRandomSort => _sort.SelectedIndex == 7;

    void SyncSort()
    {
        _order.IsEnabled = !IsRandomSort;
        _group.IsEnabled = !IsRandomSort;
        int shown = IsRandomSort ? GroupBy.None : _groupType;
        int index = _groupOptions.FindIndex(o => o.Value == shown);
        _group.SelectedIndex = index >= 0 ? index : 0;
    }

    void SetMatch(string match)
    {
        _match = match;
        SetTabActive(_matchAll, match == "all");
        SetTabActive(_matchAny, match == "any");
        RenderRules();
    }

    static void SetTabActive(Button b, bool active)
    {
        b.Classes.Set("primary", active);
        b.Classes.Set("ghost", !active);
    }

    // ---- Loading -----------------------------------------------------------------------

    async Task Init()
    {
        long categorySort = UiSettings.Instance.Settings.CategorySort;
        var loaded = await Task.Run(() =>
        {
            T Try<T>(Func<T> f, T fallback) { try { return f(); } catch { return fallback; } }
            return (
                Formats: Try(LibraryOperations.GetSupportedFormatExtensions, new SupportedFormatExtensions()),
                Tags: Try(() => ATag.GetAll(0), []),
                Persons: Try(() => Person.GetAll(0), []),
                Albums: Try(() => Album.GetAllAlbums(), []),
                Collections: Try(ACollection.List, []),
                Cameras: Try(() => ACamera.GetFromDb(categorySort), []),
                Lenses: Try(() => ACamera.GetLensesFromDb(categorySort), []),
                Locations: Try(() => ALocation.GetFromDb(categorySort), []));
        });
        _extensions = loaded.Formats.Options
            .Where(o => o.Value.Length > 0)
            .Select(o => new Option(JsonValue.Create(o.Value.ToLowerInvariant())!, o.Label.Length > 0 ? o.Label : o.Value.ToUpperInvariant()))
            .OrderBy(o => o.Value.GetValue<string>(), StringComparer.Ordinal).ToList();
        _tags = loaded.Tags.Select(t => new Option(JsonValue.Create(t.Id)!, t.Name)).ToList();
        _persons = loaded.Persons.Select(p => new Option(JsonValue.Create(p.Id)!, string.IsNullOrEmpty(p.Name) ? $"Person {p.Id}" : p.Name)).ToList();
        _albums = loaded.Albums.Select(a => new Option(JsonValue.Create(a.Id)!, a.Name)).ToList();
        _collections = loaded.Collections.Select(c => new Option(JsonValue.Create(c.Id)!, c.Name)).ToList();
        _cameras = MakeModelOptions(loaded.Cameras);
        _lenses = MakeModelOptions(loaded.Lenses);
        _locations = LocationOptions(loaded.Locations);

        _rules.Clear();
        foreach (var r in (_album?.Query.Rules ?? []).Take(MaxRules)) _rules.Add(RuleForEdit(r));
        if (_rules.Count == 0) _rules.Add(MakeRule());
        foreach (var rule in _rules)
            if (IsEmptyValue(rule.Value)) SetDefaultValue(rule);
        RenderRules();
        _name.Focus();
    }

    static List<Option> MakeModelOptions(List<ACamera> items)
    {
        var options = new List<Option>();
        foreach (var item in items)
        {
            if (string.IsNullOrEmpty(item.Make)) continue;
            options.Add(new Option(JsonValue.Create($"{item.Make}||")!, item.Make));
            foreach (var model in item.Models)
                options.Add(new Option(JsonValue.Create($"{item.Make}||{model}")!, $"{item.Make} › {model}"));
        }
        return options;
    }

    static List<Option> LocationOptions(List<ALocation> items)
    {
        var options = new List<Option>();
        foreach (var item in items)
        {
            if (string.IsNullOrEmpty(item.Admin1)) continue;
            options.Add(new Option(JsonValue.Create($"{item.Cc}||{item.Admin1}||")!, item.Admin1));
            foreach (var name in item.Names)
                options.Add(new Option(JsonValue.Create($"{item.Cc}||{item.Admin1}||{name}")!, $"{item.Admin1} › {name}"));
        }
        return options;
    }

    // ---- Rule model --------------------------------------------------------------------

    static readonly string[] Fields =
    [
        "album", "collection", "favorite", "rating", "culling", "tag", "person", "date_taken", "date_created", "date_modified",
        "name", "file_type", "media_subtype", "extension", "orientation", "width", "height", "duration", "size",
        "camera", "lens", "location", "has_gps",
    ];

    static bool IsDateField(string field) => field is "date_taken" or "date_created" or "date_modified";
    static bool IsRelativeDateOperator(string op) => op is "in_last" or "older_than";

    static string[] Operators(string field) => field switch
    {
        "name" => ["contains", "not_contains"],
        "file_type" or "media_subtype" or "extension" or "camera" or "lens" or "location" or "album" or "collection" or "culling" => ["is", "is_not"],
        "favorite" or "has_gps" or "orientation" => ["is"],
        "rating" => ["is", "is_not", "gt", "gte", "lt", "lte", "between", "empty", "not_empty"],
        "date_taken" or "date_created" or "date_modified" => ["is", "before", "after", "between", "in_last", "older_than"],
        "size" or "width" or "height" or "duration" => ["gt", "gte", "lt", "lte", "between", "empty", "not_empty"],
        "tag" or "person" => ["has", "not_has", "empty", "not_empty"],
        _ => ["is"],
    };

    Rule MakeRule(string field = "date_taken")
    {
        var rule = new Rule { Field = field, Operator = Operators(field)[0] };
        SetDefaultValue(rule);
        return rule;
    }

    static Rule RuleForEdit(SmartAlbumRuleState state)
    {
        var field = string.IsNullOrEmpty(state.Field) ? "file_type" : state.Field;
        var value = state.Value?.DeepClone();
        if (field == "file_type") value = JsonValue.Create(FileTypeValue(value));
        else if (field == "media_subtype" && value is JsonValue mv && mv.TryGetValue<string>(out var s) && s == "live_photo") value = JsonValue.Create("motion_photo");
        else if (field == "extension") value = JsonValue.Create(ExtensionValue(value));
        else if (field == "size") value = Scale(value, 1 / SizeScale);
        return new Rule
        {
            Id = string.IsNullOrEmpty(state.Id) ? Guid.NewGuid().ToString() : state.Id,
            Field = field,
            Operator = string.IsNullOrEmpty(state.Operator) ? Operators(field)[0] : state.Operator,
            Value = value,
        };
    }

    static long Today() => new DateTimeOffset(DateTime.Today).ToUnixTimeSeconds();

    void SetDefaultValue(Rule rule)
    {
        bool between = rule.Operator == "between";
        JsonNode? Range(double min, double max) => new JsonObject { ["min"] = min, ["max"] = max };
        JsonNode? First(List<Option> options) => options.FirstOrDefault()?.Value.DeepClone();
        rule.Value = rule.Field switch
        {
            "name" => JsonValue.Create(""),
            "file_type" => JsonValue.Create(1),
            "media_subtype" => JsonValue.Create("motion_photo"),
            "extension" => First(_extensions) ?? JsonValue.Create("jpg"),
            "favorite" or "has_gps" => JsonValue.Create(true),
            "orientation" => JsonValue.Create("landscape"),
            "rating" => between ? Range(1, 5) : JsonValue.Create(1),
            "culling" => JsonValue.Create(0),
            "date_taken" or "date_created" or "date_modified" => rule.Operator switch
            {
                "between" => new JsonObject { ["start"] = Today(), ["end"] = Today() + 86_400 },
                "in_last" or "older_than" => new JsonObject { ["amount"] = 7, ["unit"] = "day" },
                "is" => JsonValue.Create("this_month"),
                _ => new JsonObject { ["value"] = Today() },
            },
            "size" => between ? Range(1, 10) : JsonValue.Create(1),
            "duration" => between ? Range(60, 600) : JsonValue.Create(60),
            "width" or "height" => between ? Range(1000, 4000) : JsonValue.Create(1000),
            "tag" => First(_tags),
            "person" => First(_persons),
            "album" => First(_albums),
            "collection" => First(_collections),
            "camera" => First(_cameras),
            "lens" => First(_lenses),
            "location" => First(_locations),
            _ => null,
        };
    }

    static bool IsEmptyValue(JsonNode? value) =>
        value is null || (value is JsonValue v && v.TryGetValue<string>(out var s) && s.Length == 0);

    static double? Number(JsonNode? node)
    {
        if (node is not JsonValue v) return null;
        if (v.TryGetValue<double>(out var d)) return d;
        if (v.TryGetValue<long>(out var l)) return l;
        if (v.TryGetValue<int>(out var i)) return i;
        if (v.TryGetValue<string>(out var s) && double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p)) return p;
        return null;
    }

    static string? Str(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    static JsonNode? Get(JsonNode? node, string key) => node is JsonObject o && o.TryGetPropertyValue(key, out var n) ? n : null;

    static long FileTypeValue(JsonNode? value)
    {
        if (value is JsonObject) value = Get(value, "fileType") ?? Get(value, "file_type");
        var n = Number(value);
        return n is { } d && d != 0 ? (long)d : 1;
    }

    static string ExtensionValue(JsonNode? value)
    {
        string raw = value switch
        {
            JsonArray arr => Str(arr.FirstOrDefault()) ?? "",
            JsonObject o => Str(Get(o, "extension")) ?? "",
            _ => Str(value) ?? "",
        };
        return raw.Trim().TrimStart('.').ToLowerInvariant();
    }

    /// <summary>Multiplies numbers (or the numeric members of an object) and rounds when scaling up.</summary>
    static JsonNode? Scale(JsonNode? value, double factor)
    {
        JsonNode? One(JsonNode? n) => Number(n) is { } d && n is JsonValue v && !v.TryGetValue<string>(out _)
            ? (factor >= 1 ? JsonValue.Create((long)Math.Round(d * factor)) : JsonValue.Create(d * factor))
            : n?.DeepClone();
        if (value is JsonObject o)
        {
            var next = new JsonObject();
            foreach (var (k, v) in o) next[k] = One(v);
            return next;
        }
        return One(value);
    }

    bool IsValid(Rule rule)
    {
        if (rule.Field.Length == 0 || rule.Operator.Length == 0) return false;
        if (rule.Operator is "empty" or "not_empty") return true;
        var v = rule.Value;
        if (rule.Operator == "between")
            return (Number(Get(v, "min")) is not null && Number(Get(v, "max")) is not null)
                || (Number(Get(v, "start")) is > 0 && Number(Get(v, "end")) is > 0);
        if (IsDateField(rule.Field) && IsRelativeDateOperator(rule.Operator))
            return Number(Get(v, "amount")) is > 0 && Str(Get(v, "unit")) is "day" or "month" or "year";
        if (IsDateField(rule.Field) && rule.Operator == "is") return Str(v) is "this_week" or "this_month" or "this_year";
        if (rule.Field == "orientation") return Str(v) is "landscape" or "portrait" or "square";
        if (rule.Field == "file_type") return FileTypeValue(v) != 0;
        if (rule.Field == "media_subtype") return Str(v) is "motion_photo" or "raw_jpeg_pair";
        if (IsDateField(rule.Field)) return Number(Get(v, "value")) is > 0;
        return !IsEmptyValue(v);
    }

    void Validate()
    {
        string message = _rules.Count == 0 || !_rules.All(IsValid) ? L.Get("album.smart_edit.validation_rule") : "";
        _validation.Text = message;
        _validation.IsVisible = message.Length > 0;
        _ok.IsEnabled = (_name.Text ?? "").Trim().Length > 0 && message.Length == 0;
        _addRule.IsEnabled = _rules.Count < MaxRules;
        _rulesCount.Text = L.T("album.smart_edit.rules_count", ("count", _rules.Count), ("max", MaxRules));
    }

    void AddRule()
    {
        if (_rules.Count >= MaxRules) return;
        _rules.Add(MakeRule());
        RenderRules();
        _ruleScroll.ScrollToEnd();
    }

    void RemoveRule(Rule rule)
    {
        if (_rules.Count <= 1) return;
        _rules.Remove(rule);
        RenderRules();
    }

    // ---- Rendering ---------------------------------------------------------------------

    void RenderRules()
    {
        _ruleList.Children.Clear();
        _ruleScroll.MaxHeight = _rules.Count > 4 ? 236 : double.PositiveInfinity;
        for (int i = 0; i < _rules.Count; i++)
        {
            _ruleList.Children.Add(RuleRow(_rules[i]));
            if (i < _rules.Count - 1) _ruleList.Children.Add(Joiner());
        }
        Validate();
    }

    Control Joiner()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,*"), Height = 20, Margin = new Thickness(8, 0) };
        Border Line()
        {
            var b = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Center };
            b.Bind(Border.BackgroundProperty, b.GetResourceObservable("BaseContent5Brush"));
            return b;
        }
        var text = new TextBlock
        {
            Text = L.Get(_match == "all" ? "album.smart_edit.match_and" : "album.smart_edit.match_or").ToUpperInvariant(),
            FontSize = 9, FontWeight = FontWeight.Bold, LetterSpacing = 1.5, Opacity = 0.3, Margin = new Thickness(8, 0), VerticalAlignment = VerticalAlignment.Center,
        };
        var right = Line();
        Grid.SetColumn(text, 1);
        Grid.SetColumn(right, 2);
        grid.Children.Add(Line());
        grid.Children.Add(text);
        grid.Children.Add(right);
        return grid;
    }

    Control RuleRow(Rule rule)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("1*,88,1.45*,28"), ColumnSpacing = 8, Margin = new Thickness(4, 4) };

        var field = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 12 };
        field.ItemsSource = Fields.Select(f => L.Get($"album.smart_edit.fields.{f}")).ToList();
        field.SelectedIndex = Math.Max(0, Array.IndexOf(Fields, rule.Field));
        field.SelectionChanged += (_, _) =>
        {
            if (field.SelectedIndex < 0 || Fields[field.SelectedIndex] == rule.Field) return;
            rule.Field = Fields[field.SelectedIndex];
            rule.Operator = Operators(rule.Field)[0];
            SetDefaultValue(rule);
            RenderRules();
        };

        var ops = Operators(rule.Field);
        var op = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 12 };
        op.ItemsSource = ops.Select(o => L.Get($"album.smart_edit.operators.{o}")).ToList();
        op.SelectedIndex = Math.Max(0, Array.IndexOf(ops, rule.Operator));
        op.SelectionChanged += (_, _) =>
        {
            if (op.SelectedIndex < 0 || ops[op.SelectedIndex] == rule.Operator) return;
            rule.Operator = ops[op.SelectedIndex];
            SetDefaultValue(rule);
            RenderRules();
        };

        var value = ValueControl(rule);
        var remove = new IconButton { Icon = "minus", Size = IconButtonSize.Small, Tooltip = L.Get("album.smart_edit.remove_rule"), IsEnabled = _rules.Count > 1 };
        remove.Click += (_, _) => RemoveRule(rule);

        Grid.SetColumn(op, 1);
        Grid.SetColumn(value, 2);
        Grid.SetColumn(remove, 3);
        grid.Children.Add(field);
        grid.Children.Add(op);
        grid.Children.Add(value);
        grid.Children.Add(remove);
        return grid;
    }

    Control ValueControl(Rule rule)
    {
        if (rule.Operator is "empty" or "not_empty" && !IsDateField(rule.Field))
            return new TextBlock { Text = "-", FontSize = 12, Opacity = 0.3, VerticalAlignment = VerticalAlignment.Center };
        switch (rule.Field)
        {
            case "file_type":
                return Select(rule, [
                    new(JsonValue.Create(1)!, L.Array("toolbar.filter.file_type_options").ElementAtOrDefault(1) is { Length: > 0 } a ? a : "Image"),
                    new(JsonValue.Create(4)!, L.Array("toolbar.filter.file_type_options").ElementAtOrDefault(2) is { Length: > 0 } b ? b : "RAW"),
                    new(JsonValue.Create(2)!, L.Array("toolbar.filter.file_type_options").ElementAtOrDefault(3) is { Length: > 0 } c ? c : "Video"),
                ]);
            case "culling":
                return Select(rule, [
                    new(JsonValue.Create(0)!, L.Get("culling.unreviewed")),
                    new(JsonValue.Create(1)!, L.Get("culling.picks")),
                    new(JsonValue.Create(2)!, L.Get("culling.rejected")),
                ]);
            case "media_subtype":
                return Select(rule, [
                    new(JsonValue.Create("motion_photo")!, L.Get("album.smart_edit.media_subtypes.live_motion_photos")),
                    new(JsonValue.Create("raw_jpeg_pair")!, L.Get("album.smart_edit.media_subtypes.raw_jpeg_pair")),
                ]);
            case "extension":
            {
                var ext = ExtensionValue(rule.Value);
                var options = _extensions;
                if (ext.Length > 0 && !options.Any(o => o.Value.GetValue<string>() == ext))
                    options = [.. options, new Option(JsonValue.Create(ext)!, $"{ext.ToUpperInvariant()} (Custom Extension)")];
                rule.Value = JsonValue.Create(ext);
                return Select(rule, options);
            }
            case "favorite" or "has_gps":
                return Select(rule, [
                    new(JsonValue.Create(true)!, L.Get("album.smart_edit.boolean.yes")),
                    new(JsonValue.Create(false)!, L.Get("album.smart_edit.boolean.no")),
                ]);
            case "orientation":
                return Select(rule, new[] { "landscape", "portrait", "square" }
                    .Select(o => new Option(JsonValue.Create(o)!, L.Get($"album.smart_edit.orientation_values.{o}"))).ToList());
            case "rating":
                return rule.Operator == "between" ? RangeInput(rule, "", 0, 5) : NumberInput(rule, "", 0, 5);
            case "date_taken" or "date_created" or "date_modified":
                return DateControl(rule);
            case "size":
                return rule.Operator == "between" ? RangeInput(rule, "MB", 0, null, decimals: true) : NumberInput(rule, "MB", 0, null, decimals: true);
            case "width" or "height":
                return rule.Operator == "between" ? RangeInput(rule, "px", 0, null) : NumberInput(rule, "px", 0, null);
            case "duration":
                return rule.Operator == "between" ? RangeInput(rule, "s", 0, null) : NumberInput(rule, "s", 0, null);
            case "tag": return Select(rule, _tags);
            case "person": return Select(rule, _persons);
            case "album": return Select(rule, _albums);
            case "collection": return Select(rule, _collections);
            case "camera": return Select(rule, _cameras);
            case "lens": return Select(rule, _lenses);
            case "location": return Select(rule, _locations);
            default:
            {
                var text = new TextBox { Text = Str(rule.Value) ?? "", FontSize = 12 };
                text.TextChanged += (_, _) =>
                {
                    rule.Value = JsonValue.Create(text.Text ?? "");
                    Validate();
                };
                return text;
            }
        }
    }

    ComboBox Select(Rule rule, List<Option> options, Action<JsonNode>? onSelect = null)
    {
        var combo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 12, ItemsSource = options };
        var current = rule.Value?.ToJsonString();
        combo.SelectedIndex = options.FindIndex(o => o.Value.ToJsonString() == current);
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex < 0) return;
            var value = options[combo.SelectedIndex].Value.DeepClone();
            if (onSelect is not null) onSelect(value);
            else rule.Value = value;
            Validate();
        };
        return combo;
    }

    Control WithUnit(NumericUpDown input, string unit)
    {
        if (unit.Length == 0) return input;
        input.InnerRightContent = new TextBlock { Text = unit.ToUpperInvariant(), FontSize = 10, Opacity = 0.4, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        return input;
    }

    NumericUpDown Numeric(double? value, double? min, double? max, bool decimals, Action<double?> changed)
    {
        var input = new NumericUpDown
        {
            Value = value is { } v ? (decimal)v : null,
            Minimum = min is { } mn ? (decimal)mn : decimal.MinValue,
            Maximum = max is { } mx ? (decimal)mx : decimal.MaxValue,
            Increment = 1,
            FormatString = decimals ? "0.###" : "0",
            ShowButtonSpinner = false,
            FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        input.ValueChanged += (_, e) => changed(e.NewValue is { } d ? (double)d : null);
        return input;
    }

    Control NumberInput(Rule rule, string unit, double? min, double? max, bool decimals = false) =>
        WithUnit(Numeric(Number(rule.Value), min, max, decimals, v =>
        {
            rule.Value = v is { } d ? JsonValue.Create(d) : null;
            Validate();
        }), unit);

    Control RangeInput(Rule rule, string unit, double? min, double? max, bool decimals = false)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,*"), ColumnSpacing = 4 };
        void Set(string key, double? v)
        {
            var obj = rule.Value as JsonObject ?? new JsonObject();
            obj[key] = v is { } d ? JsonValue.Create(d) : null;
            rule.Value = obj;
            Validate();
        }
        var from = WithUnit(Numeric(Number(Get(rule.Value, "min")), min, max, decimals, v => Set("min", v)), unit);
        var dash = new TextBlock { Text = "-", Opacity = 0.4, VerticalAlignment = VerticalAlignment.Center };
        var to = WithUnit(Numeric(Number(Get(rule.Value, "max")), min, max, decimals, v => Set("max", v)), unit);
        Grid.SetColumn(dash, 1);
        Grid.SetColumn(to, 2);
        grid.Children.Add(from);
        grid.Children.Add(dash);
        grid.Children.Add(to);
        return grid;
    }

    Control DateControl(Rule rule)
    {
        var value = rule.Value;
        if (rule.Operator == "is")
        {
            if (Str(value) is not ("this_week" or "this_month" or "this_year")) rule.Value = JsonValue.Create("this_week");
            return Select(rule, new[] { "this_week", "this_month", "this_year" }
                .Select(p => new Option(JsonValue.Create(p)!, L.Get($"album.smart_edit.date_periods.{p}"))).ToList());
        }
        if (IsRelativeDateOperator(rule.Operator))
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,110"), ColumnSpacing = 4 };
            var amount = Numeric(Number(Get(value, "amount")) ?? 7, 1, null, false, v =>
            {
                rule.Value = new JsonObject { ["amount"] = v ?? 0, ["unit"] = Str(Get(rule.Value, "unit")) ?? "day" };
                Validate();
            });
            string[] units = ["day", "month", "year"];
            var unit = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 12, ItemsSource = units.Select(u => L.Get($"album.smart_edit.date_units.{u}")).ToList() };
            unit.SelectedIndex = Math.Max(0, Array.IndexOf(units, Str(Get(value, "unit")) ?? "day"));
            unit.SelectionChanged += (_, _) =>
            {
                rule.Value = new JsonObject { ["amount"] = Number(Get(rule.Value, "amount")) ?? 7, ["unit"] = units[Math.Max(0, unit.SelectedIndex)] };
                Validate();
            };
            Grid.SetColumn(unit, 1);
            grid.Children.Add(amount);
            grid.Children.Add(unit);
            return grid;
        }
        if (rule.Operator == "between")
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 4 };
            // The end is exclusive: show the day before it and store the day after the picked date.
            var start = DateInput(Number(Get(value, "start")), 0, v => SetKey(rule, "start", v));
            var end = DateInput(Number(Get(value, "end")) is { } e && e > 0 ? e - 1 : null, 86_400, v => SetKey(rule, "end", v));
            Grid.SetColumn(end, 1);
            grid.Children.Add(start);
            grid.Children.Add(end);
            return grid;
        }
        return DateInput(Number(Get(value, "value")), 0, v => SetKey(rule, "value", v));
    }

    void SetKey(Rule rule, string key, long? unix)
    {
        var obj = rule.Value as JsonObject ?? new JsonObject();
        obj[key] = unix is { } u ? JsonValue.Create(u) : null;
        rule.Value = obj;
        Validate();
    }

    static CalendarDatePicker DateInput(double? unix, long offset, Action<long?> changed)
    {
        var picker = new CalendarDatePicker
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            FontSize = 12,
            SelectedDateFormat = CalendarDatePickerFormat.Custom,
            CustomDateFormatString = "yyyy-MM-dd",
            PlaceholderText = "YYYY-MM-DD",
        };
        if (unix is { } u && u > 0) picker.SelectedDate = DateTimeOffset.FromUnixTimeSeconds((long)u).LocalDateTime.Date;
        picker.SelectedDateChanged += (_, _) =>
            changed(picker.SelectedDate is { } d ? new DateTimeOffset(d.Date).ToUnixTimeSeconds() + offset : null);
        return picker;
    }

    // ---- Result ------------------------------------------------------------------------

    JsonNode? ValueForSave(Rule rule)
    {
        if (rule.Field == "file_type") return JsonValue.Create(FileTypeValue(rule.Value));
        if (rule.Field == "extension") return JsonValue.Create(ExtensionValue(rule.Value));
        if (rule.Field == "size") return Scale(rule.Value, SizeScale);
        if (IsDateField(rule.Field)) return rule.Value?.DeepClone();
        return Scale(rule.Value, 1);
    }

    void Confirm()
    {
        if (!_ok.IsEnabled) return;
        var now = Time.Now();
        Close(new CustomSmartAlbumState
        {
            Id = _album?.Id is { Length: > 0 } id ? id : Guid.NewGuid().ToString(),
            Name = (_name.Text ?? "").Trim(),
            Description = (_description.Text ?? "").Trim(),
            Source = "rules",
            Query = new SmartAlbumQueryState
            {
                Version = 1,
                Match = _match,
                Rules = _rules.Take(MaxRules).Select(r => new SmartAlbumRuleState { Id = r.Id, Field = r.Field, Operator = r.Operator, Value = ValueForSave(r) }).ToList(),
            },
            Group = new SmartAlbumGroupState { Type = _groupType },
            Sort = new SmartAlbumSortState { Type = Math.Max(0, _sort.SelectedIndex), Order = Math.Max(0, _order.SelectedIndex) },
            CoverFileId = _album?.CoverFileId,
            // Editing rules changes the result set, so the count is requested again.
            Count = null,
            CreatedAt = _album is { } existing && existing.CreatedAt > DateTimeOffset.UnixEpoch ? existing.CreatedAt : now,
            UpdatedAt = now,
        });
    }
}
