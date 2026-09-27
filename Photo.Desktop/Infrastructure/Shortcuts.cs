using Avalonia.Input;

namespace Photo.Desktop.Infrastructure;

/// <summary>Keyboard shortcuts (shortcuts.ts): same action ids, bindings and labels.</summary>
public static class Shortcuts
{
    [Flags]
    enum Mod { None = 0, Ctrl = 1, Meta = 2, Alt = 4, Shift = 8, CmdOrCtrl = 16 }

    enum Os { Mac, Windows, Linux }

    sealed record Binding(Key Key, Mod Mods, string Label, bool AllowShift = false, Os[]? Platforms = null, string? MacLabel = null);

    static readonly Os Platform = OperatingSystem.IsMacOS() ? Os.Mac : OperatingSystem.IsLinux() ? Os.Linux : Os.Windows;

    static Binding B(Key key, string label, bool allowShift = false) => new(key, Mod.None, label, allowShift);
    static Binding Cmd(Key key, string ctrlLabel, string macLabel, bool allowShift = false) => new(key, Mod.CmdOrCtrl, ctrlLabel, allowShift, null, macLabel);
    static Binding Shift(Key key, string label, string macLabel) => new(key, Mod.Shift, label, false, null, macLabel);

    static readonly Dictionary<string, Binding[]> Map = new()
    {
        ["app.sidebar.toggle"] = [Cmd(Key.B, "Ctrl+B", "⌘B", true)],
        ["app.scale.increase"] = [Cmd(Key.OemPlus, "Ctrl+=", "⌘="), Cmd(Key.Add, "Ctrl++", "⌘+")],
        ["app.scale.decrease"] = [Cmd(Key.OemMinus, "Ctrl+-", "⌘-"), Cmd(Key.Subtract, "Ctrl+-", "⌘-")],
        ["app.scale.reset"] = [Cmd(Key.D0, "Ctrl+0", "⌘0"), Cmd(Key.NumPad0, "Ctrl+0", "⌘0")],
        ["app.preferences"] = [Cmd(Key.OemComma, "Ctrl+,", "⌘,")],
        ["app.search"] = [Cmd(Key.Oem2, "Ctrl+/", "⌘/")],
        ["file.openNewWindow"] = [Cmd(Key.Enter, "Ctrl+Enter", "⌘⏎", true)],
        ["file.openExternalApp"] = [Cmd(Key.E, "Ctrl+E", "⌘E")],
        ["file.editImage"] = [B(Key.E, "E", true)],
        ["file.copy"] = [Cmd(Key.C, "Ctrl+C", "⌘C", true)],
        ["file.paste"] = [Cmd(Key.V, "Ctrl+V", "⌘V")],
        ["file.selectAll"] = [Cmd(Key.A, "Ctrl+A", "⌘A")],
        ["file.selectNone"] = [Cmd(Key.D, "Ctrl+D", "⌘D")],
        ["file.invertSelection"] = [Cmd(Key.I, "Ctrl+I", "⌘I")],
        ["file.rename"] =
        [
            new(Key.Enter, Mod.None, "⏎", true, [Os.Mac]),
            new(Key.F2, Mod.None, "F2", true, [Os.Windows, Os.Linux]),
        ],
        ["file.moveTo"] = [B(Key.M, "M", true)],
        ["file.moveToFolder"] = [new(Key.M, Mod.CmdOrCtrl | Mod.Shift, "Ctrl+Shift+M", false, null, "⇧⌘M")],
        ["file.trash"] =
        [
            new(Key.Back, Mod.Meta, "⌘⌫", true, [Os.Mac]),
            new(Key.Delete, Mod.None, "Del", true, [Os.Windows, Os.Linux]),
        ],
        ["file.reveal"] = [Cmd(Key.R, "Ctrl+R", "⌘R")],
        ["file.searchSimilar"] = [B(Key.S, "S", true)],
        ["meta.favorite"] = [B(Key.F, "F", true)],
        ["meta.rating.clear"] = [B(Key.D0, "0"), B(Key.NumPad0, "0")],
        ["meta.rating.one"] = [B(Key.D1, "1"), B(Key.NumPad1, "1")],
        ["meta.rating.two"] = [B(Key.D2, "2"), B(Key.NumPad2, "2")],
        ["meta.rating.three"] = [B(Key.D3, "3"), B(Key.NumPad3, "3")],
        ["meta.rating.four"] = [B(Key.D4, "4"), B(Key.NumPad4, "4")],
        ["meta.rating.five"] = [B(Key.D5, "5"), B(Key.NumPad5, "5")],
        ["meta.culling.pick"] = [B(Key.P, "P")],
        ["meta.culling.reject"] = [B(Key.X, "X", true)],
        ["meta.culling.unreviewed"] = [B(Key.U, "U", true)],
        ["meta.tag"] = [B(Key.T, "T", true)],
        ["meta.collection"] = [B(Key.B, "B")],
        ["meta.comment"] = [B(Key.C, "C", true)],
        ["meta.rotate"] = [B(Key.R, "R")],
        ["meta.rotateCounterclockwise"] = [Shift(Key.R, "Shift+R", "⇧R")],
        ["meta.info"] = [B(Key.I, "I", true), Cmd(Key.I, "Ctrl+I", "⌘I", true)],
        ["view.quickPreview"] = [new(Key.Enter, Mod.None, "Enter", false, [Os.Windows, Os.Linux]), B(Key.Space, "Space")],
        ["view.close"] = [B(Key.Escape, "Esc")],
        ["view.next"] = [B(Key.Right, "→")],
        ["view.previous"] = [B(Key.Left, "←")],
        ["view.first"] = [new(Key.Up, Mod.Meta, "⌘↑", false, [Os.Mac]), new(Key.Home, Mod.None, "Home", false, [Os.Windows, Os.Linux])],
        ["view.last"] = [new(Key.Down, Mod.Meta, "⌘↓", false, [Os.Mac]), new(Key.End, Mod.None, "End", false, [Os.Windows, Os.Linux])],
        ["view.pageUp"] = [new(Key.PageUp, Mod.None, "PgUp", false, null, "Fn↑")],
        ["view.pageDown"] = [new(Key.PageDown, Mod.None, "PgDn", false, null, "Fn↓")],
        ["view.zoomIn"] = [B(Key.OemPlus, "="), B(Key.Add, "+")],
        ["view.zoomOut"] = [B(Key.OemMinus, "-"), B(Key.Subtract, "-")],
        ["view.zoomInDirectional"] = [B(Key.Up, "↑")],
        ["view.zoomOutDirectional"] = [B(Key.Down, "↓")],
        ["view.zoomFit"] = [B(Key.Space, "Space")],
        ["view.cycleBackground"] = [Shift(Key.B, "Shift+B", "⇧B")],
        ["view.backgroundTheme"] = [Shift(Key.D1, "Shift+1", "⇧1")],
        ["view.backgroundBlack"] = [Shift(Key.D2, "Shift+2", "⇧2")],
        ["view.backgroundDarkGray"] = [Shift(Key.D3, "Shift+3", "⇧3")],
        ["view.backgroundMediumGray"] = [Shift(Key.D4, "Shift+4", "⇧4")],
        ["view.backgroundLightGray"] = [Shift(Key.D5, "Shift+5", "⇧5")],
        ["view.backgroundWhite"] = [Shift(Key.D6, "Shift+6", "⇧6")],
        ["view.togglePane"] = [B(Key.Tab, "Tab")],
        ["slideshow.toggle"] = [Shift(Key.P, "Shift+P", "⇧P")],
    };

    /// <summary>All action ids in definition order (settings shortcut list).</summary>
    public static readonly string[] ViewBackgroundActions =
    [
        "view.backgroundTheme", "view.backgroundBlack", "view.backgroundDarkGray", "view.backgroundMediumGray",
        "view.backgroundLightGray", "view.backgroundWhite",
    ];

    static bool Available(Binding b) => b.Platforms is null || b.Platforms.Contains(Platform);

    public static bool Matches(string actionId, KeyEventArgs e) => Matches(actionId, e.Key, e.KeyModifiers);

    public static bool Matches(string actionId, Key key, KeyModifiers modifiers)
    {
        if (!Map.TryGetValue(actionId, out var bindings)) return false;
        foreach (var b in bindings)
        {
            if (!Available(b) || b.Key != key) continue;
            bool expectsCtrl = b.Mods.HasFlag(Mod.Ctrl) || (b.Mods.HasFlag(Mod.CmdOrCtrl) && Platform != Os.Mac);
            bool expectsMeta = b.Mods.HasFlag(Mod.Meta) || (b.Mods.HasFlag(Mod.CmdOrCtrl) && Platform == Os.Mac);
            bool expectsShift = b.Mods.HasFlag(Mod.Shift);
            if (modifiers.HasFlag(KeyModifiers.Control) != expectsCtrl) continue;
            if (modifiers.HasFlag(KeyModifiers.Meta) != expectsMeta) continue;
            if (modifiers.HasFlag(KeyModifiers.Alt) != b.Mods.HasFlag(Mod.Alt)) continue;
            if (!(b.AllowShift && !expectsShift) && modifiers.HasFlag(KeyModifiers.Shift) != expectsShift) continue;
            return true;
        }
        return false;
    }

    public static IReadOnlyList<string> Labels(string actionId) =>
        Map.TryGetValue(actionId, out var bindings)
            ? bindings.Where(Available).Select(b => Platform == Os.Mac && b.MacLabel is not null ? b.MacLabel : b.Label).Distinct().ToList()
            : [];

    public static string Label(string actionId) => Labels(actionId).FirstOrDefault() ?? "";

    /// <summary>Rating 0–5 matched by the event, or null.</summary>
    public static int? MatchedRating(KeyEventArgs e)
    {
        string[] ids = ["meta.rating.clear", "meta.rating.one", "meta.rating.two", "meta.rating.three", "meta.rating.four", "meta.rating.five"];
        for (int i = 0; i < ids.Length; i++) if (Matches(ids[i], e)) return i;
        return null;
    }

    /// <summary>Culling flag (1 pick, 2 reject, 0 unreviewed) matched by the event, or null.</summary>
    public static int? MatchedCulling(KeyEventArgs e)
    {
        if (Matches("meta.culling.pick", e)) return 1;
        if (Matches("meta.culling.reject", e)) return 2;
        if (Matches("meta.culling.unreviewed", e)) return 0;
        return null;
    }

    public static int? MatchedViewBackground(KeyEventArgs e)
    {
        for (int i = 0; i < ViewBackgroundActions.Length; i++) if (Matches(ViewBackgroundActions[i], e)) return i;
        return null;
    }
}
