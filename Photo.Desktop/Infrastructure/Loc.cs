using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using Avalonia.Data;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;

namespace Photo.Desktop.Infrastructure;

/// <summary>
/// Translations loaded from Assets/Locales/*.json (the same files vue-i18n used). Keys are dotted
/// paths ("sidebar.library"); array entries are addressed by index ("settings.grid.style_options.2").
/// Placeholders use vue-i18n's "{name}" syntax.
/// </summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc Instance { get; } = new();

    public static readonly (string Code, string Name)[] Languages =
    [
        ("en", "English"), ("zh", "简体中文"), ("es", "Español"), ("fr", "Français"), ("de", "Deutsch"),
        ("ja", "日本語"), ("ko", "한국어"), ("ru", "Русский"), ("pt", "Português"),
    ];

    readonly Dictionary<string, Dictionary<string, string>> _tables = new();
    Dictionary<string, string> _current = new();
    Dictionary<string, string> _fallback = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Language { get; private set; } = "en";

    public event Action? LanguageChanged;

    Loc()
    {
        _fallback = Load("en");
        _current = _fallback;
    }

    public void SetLanguage(string? code)
    {
        code = Languages.Any(l => l.Code == code) ? code! : "en";
        if (code == Language && _current.Count > 0) return;
        Language = code;
        _current = Load(code);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
        LanguageChanged?.Invoke();
    }

    Dictionary<string, string> Load(string code)
    {
        if (_tables.TryGetValue(code, out var table)) return table;
        table = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            using var stream = AssetLoader.Open(new Uri($"avares://Photo.Desktop/Assets/Locales/{code}.json"));
            using var doc = JsonDocument.Parse(stream);
            Flatten(doc.RootElement, "", table);
        }
        catch (Exception e)
        {
            Photo.Library.Core.Log.Error($"Failed to load locale {code}: {e.Message}");
        }
        _tables[code] = table;
        return table;
    }

    static void Flatten(JsonElement element, string prefix, Dictionary<string, string> into)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var p in element.EnumerateObject())
                    Flatten(p.Value, prefix.Length == 0 ? p.Name : $"{prefix}.{p.Name}", into);
                break;
            case JsonValueKind.Array:
                int i = 0;
                foreach (var item in element.EnumerateArray()) Flatten(item, $"{prefix}.{i++}", into);
                into[$"{prefix}.length"] = i.ToString(CultureInfo.InvariantCulture);
                break;
            case JsonValueKind.String:
                into[prefix] = element.GetString() ?? "";
                break;
            default:
                into[prefix] = element.ToString();
                break;
        }
    }

    /// <summary>Indexer used by XAML bindings; missing keys fall back to English, then to the key.</summary>
    public string this[string key] => Get(key);

    public string Get(string key) =>
        _current.TryGetValue(key, out var v) ? v : _fallback.TryGetValue(key, out var f) ? f : key;

    public bool Has(string key) => _current.ContainsKey(key) || _fallback.ContainsKey(key);

    /// <summary>Translate with named arguments: T("collection.added_toast", ("count", 3)).</summary>
    public string T(string key, params (string Name, object? Value)[] args)
    {
        var text = Get(key);
        foreach (var (name, value) in args)
            text = text.Replace("{" + name + "}", Convert.ToString(value, CultureInfo.CurrentCulture) ?? "");
        return text;
    }

    /// <summary>A string array from the locale ("settings.grid.style_options").</summary>
    public IReadOnlyList<string> Array(string key)
    {
        var table = _current.ContainsKey($"{key}.length") ? _current : _fallback;
        if (!table.TryGetValue($"{key}.length", out var lenText) || !int.TryParse(lenText, out var len)) return [];
        var result = new string[len];
        for (int i = 0; i < len; i++) result[i] = table.TryGetValue($"{key}.{i}", out var s) ? s : "";
        return result;
    }

    /// <summary>The culture used for number and date formatting.</summary>
    public CultureInfo Culture => Language switch
    {
        "zh" => CultureInfo.GetCultureInfo("zh-CN"),
        "pt" => CultureInfo.GetCultureInfo("pt-BR"),
        _ => CultureInfo.GetCultureInfo(Language),
    };
}

/// <summary>XAML: Text="{i:T sidebar.library}" — updates live when the language changes.</summary>
public sealed class TExtension(string key) : MarkupExtension
{
    public string Key { get; set; } = key;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new ReflectionBinding($"[{Key}]") { Source = Loc.Instance, Mode = BindingMode.OneWay };
}
