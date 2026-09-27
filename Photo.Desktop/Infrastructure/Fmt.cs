using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Photo.Desktop.Infrastructure;

/// <summary>Display formatting shared by all views (ports of utils.ts helpers).</summary>
public static partial class Fmt
{
    public static char Separator => Path.DirectorySeparatorChar;

    /// <summary>"0 KB", "12 KB", "3.40 MB" …</summary>
    public static string FileSize(long? bytes)
    {
        if (bytes is null) return "";
        if (bytes == 0) return "0 KB";
        string[] sizes = ["KB", "MB", "GB", "TB"];
        int i = Math.Max((int)Math.Floor(Math.Log(bytes.Value) / Math.Log(1024)) - 1, 0);
        i = Math.Min(i, sizes.Length - 1);
        double size = bytes.Value / Math.Pow(1024, i + 1);
        return i == 0 ? $"{size.ToString("0", CultureInfo.InvariantCulture)} {sizes[i]}" : $"{size.ToString("0.00", CultureInfo.InvariantCulture)} {sizes[i]}";
    }

    public static string Number(long value) => value.ToString("N0", Loc.Instance.Culture);

    static readonly (int W, int H, string Label)[] CommonRatios =
    [
        (1, 1, "1:1"), (2, 1, "2:1"), (1, 2, "1:2"), (4, 3, "4:3"), (3, 4, "3:4"), (3, 2, "3:2"), (2, 3, "2:3"),
        (16, 9, "16:9"), (9, 16, "9:16"), (16, 10, "16:10"), (10, 16, "10:16"), (5, 4, "5:4"),
    ];

    /// <summary>"4000 × 3000 (12.0 MP)", optionally with the aspect ratio.</summary>
    public static string Dimension(long? width, long? height, bool showRatio = false)
    {
        if (width is not > 0 || height is not > 0) return "";
        long w = width.Value, h = height.Value, pixels = w * h;
        var pixelText = pixels >= 1_000_000
            ? $"({(pixels / 1_000_000.0).ToString("0.0", CultureInfo.InvariantCulture)} MP)"
            : $"({pixels.ToString("N0", CultureInfo.InvariantCulture)} px)";
        var ratio = showRatio ? AspectRatio(w, h) : null;
        return $"{w} × {h}{(ratio is null ? "" : $" · {ratio}")} {pixelText}";
    }

    static string AspectRatio(long w, long h)
    {
        double actual = (double)w / h;
        foreach (var (rw, rh, label) in CommonRatios)
            if (Math.Abs(actual - (double)rw / rh) < 0.001) return label;
        long g = Gcd(w, h);
        long sw = w / g, sh = h / g;
        if (sw <= 20 && sh <= 20) return $"{sw}:{sh}";
        return $"{actual.ToString("0.00", CultureInfo.InvariantCulture)}:1";
    }

    static long Gcd(long a, long b) => b == 0 ? a : Gcd(b, a % b);

    public static string Duration(TimeSpan duration)
    {
        long seconds = (long)Math.Floor(Math.Max(0, duration.TotalSeconds));
        long h = seconds / 3600, m = seconds % 3600 / 60, s = seconds % 60;
        return h > 0 ? $"{h}:{m:00}:{s:00}" : $"{m}:{s:00}";
    }

    public static string CameraInfo(string? make, string? model)
    {
        if (string.IsNullOrEmpty(make) && string.IsNullOrEmpty(model)) return "";
        if (string.IsNullOrEmpty(make)) return model!;
        if (string.IsNullOrEmpty(model)) return make;
        return model.Contains(make, StringComparison.OrdinalIgnoreCase) ? model : $"{make} {model}";
    }

    [GeneratedRegex(@"-?\d+(?:\.\d+)?")]
    private static partial Regex NumberPattern();

    /// <summary>Round EXIF numbers for display without changing the stored precision.</summary>
    public static string CaptureSettingValue(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        return NumberPattern().Replace(value, m =>
            double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)
                ? Math.Round(n, 2).ToString(CultureInfo.InvariantCulture)
                : m.Value);
    }

    public static string CaptureSettings(string? focal, string? exposure, string? fNumber, string? iso, string? bias)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(focal)) parts.Add(CaptureSettingValue(focal));
        if (!string.IsNullOrEmpty(exposure)) parts.Add(CaptureSettingValue(exposure));
        if (!string.IsNullOrEmpty(fNumber)) parts.Add(CaptureSettingValue(fNumber));
        if (!string.IsNullOrEmpty(iso)) parts.Add($"ISO {CaptureSettingValue(iso)}");
        if (!string.IsNullOrEmpty(bias)) parts.Add(CaptureSettingValue(bias));
        return string.Join(", ", parts);
    }

    /// <summary>Shorten a file name in the middle while keeping its extension.</summary>
    public static string ShortenFilename(string? fileName, int maxLength = 16)
    {
        if (string.IsNullOrEmpty(fileName)) return "";
        if (fileName.Length <= maxLength) return fileName;
        int extIndex = fileName.LastIndexOf('.');
        if (extIndex < 0)
        {
            int keep = maxLength - 3;
            int front = (keep + 1) / 2, back = keep / 2;
            return fileName[..front] + "..." + fileName[^back..];
        }
        var name = fileName[..extIndex];
        var ext = fileName[extIndex..];
        int k = maxLength - ext.Length - 3;
        if (k <= 0) return fileName[..(maxLength - 3)] + "...";
        int f = (k + 1) / 2, b = k / 2;
        return name[..Math.Min(f, name.Length)] + "..." + (b > 0 ? name[^Math.Min(b, name.Length)..] : "") + ext;
    }

    public static (string Name, string Ext) SplitFileName(string fileName)
    {
        int idx = fileName.LastIndexOf('.');
        return idx <= 0 ? (fileName, "") : (fileName[..idx], fileName[(idx + 1)..]);
    }

    public static string FileExtension(string? fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return "";
        int idx = fileName.LastIndexOf('.');
        return idx < 0 ? "" : fileName[(idx + 1)..];
    }

    public static bool IsValidFileName(string name) => name.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|']) < 0;

    // ---------------------------------------------------------------------------------
    // Dates
    // ---------------------------------------------------------------------------------

    /// <summary>Format a point in time, in local time, with a date-fns pattern from the locale files.</summary>
    public static string Timestamp(DateTimeOffset? time, string pattern)
    {
        if (time is not { } t || t == DateTimeOffset.UnixEpoch) return "";
        try { return DateFns(t.LocalDateTime, pattern); }
        catch { return ""; }
    }

    public static string Date(int year, int month, int day, string pattern)
    {
        try { return DateFns(new DateTime(year, Math.Clamp(month, 1, 12), Math.Clamp(day, 1, DateTime.DaysInMonth(year, Math.Clamp(month, 1, 12)))), pattern); }
        catch { return ""; }
    }

    /// <summary>Format with a date-fns pattern (the tokens the locale files use).</summary>
    public static string DateFns(DateTime dt, string pattern)
    {
        var culture = Loc.Instance.Culture;
        var sb = new StringBuilder();
        int i = 0;
        while (i < pattern.Length)
        {
            char c = pattern[i];
            if (c == '\'')
            {
                int end = pattern.IndexOf('\'', i + 1);
                if (end < 0) end = pattern.Length;
                sb.Append(pattern, i + 1, end - i - 1);
                i = end + 1;
                continue;
            }
            int run = 1;
            while (i + run < pattern.Length && pattern[i + run] == c) run++;
            var token = pattern.Substring(i, run);
            // "do" (ordinal day) is a two-letter token.
            if (token == "d" && i + 1 < pattern.Length && pattern[i + 1] == 'o')
            {
                sb.Append(Ordinal(dt.Day));
                i += 2;
                continue;
            }
            sb.Append(token switch
            {
                "yyyy" => dt.Year.ToString("0000", CultureInfo.InvariantCulture),
                "yy" => (dt.Year % 100).ToString("00", CultureInfo.InvariantCulture),
                "MMMM" => culture.DateTimeFormat.GetMonthName(dt.Month),
                "MMM" => culture.DateTimeFormat.GetAbbreviatedMonthName(dt.Month),
                "MM" => dt.Month.ToString("00", CultureInfo.InvariantCulture),
                "M" => dt.Month.ToString(CultureInfo.InvariantCulture),
                "dd" => dt.Day.ToString("00", CultureInfo.InvariantCulture),
                "d" => dt.Day.ToString(CultureInfo.InvariantCulture),
                "EEEE" or "eeee" => culture.DateTimeFormat.GetDayName(dt.DayOfWeek),
                "EEE" or "eee" or "E" => culture.DateTimeFormat.GetAbbreviatedDayName(dt.DayOfWeek),
                "HH" => dt.Hour.ToString("00", CultureInfo.InvariantCulture),
                "H" => dt.Hour.ToString(CultureInfo.InvariantCulture),
                "hh" => (dt.Hour % 12 == 0 ? 12 : dt.Hour % 12).ToString("00", CultureInfo.InvariantCulture),
                "h" => (dt.Hour % 12 == 0 ? 12 : dt.Hour % 12).ToString(CultureInfo.InvariantCulture),
                "mm" => dt.Minute.ToString("00", CultureInfo.InvariantCulture),
                "ss" => dt.Second.ToString("00", CultureInfo.InvariantCulture),
                "a" => dt.Hour < 12 ? culture.DateTimeFormat.AMDesignator : culture.DateTimeFormat.PMDesignator,
                _ => char.IsLetter(c) ? token : token,
            });
            i += run;
        }
        return sb.ToString();
    }

    static string Ordinal(int day)
    {
        if (Loc.Instance.Language != "en") return day.ToString(CultureInfo.InvariantCulture);
        var suffix = (day % 100) is 11 or 12 or 13 ? "th" : (day % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return day + suffix;
    }

    /// <summary>Local-time range for a calendar selection (month -1 = whole year, day -1 = whole month).</summary>
    public static DateFilter.Between CalendarRange(int year, int month, int day)
    {
        DateTime start, end;
        if (month == -1)
        {
            start = new DateTime(year, 1, 1);
            end = start.AddYears(1);
        }
        else if (day == -1)
        {
            start = new DateTime(year, month, 1);
            end = start.AddMonths(1);
        }
        else
        {
            start = new DateTime(year, month, day);
            end = start.AddDays(1);
        }
        return new DateFilter.Between(new DateTimeOffset(start), new DateTimeOffset(end));
    }

    public static string RelativeTime(DateTimeOffset time)
    {
        double diff = Math.Abs((DateTimeOffset.UtcNow - time).TotalSeconds);
        var loc = Loc.Instance;
        if (diff < 10) return loc.Get("format.relative_time.just_now");
        if (diff < 60) return loc.T("format.relative_time.seconds", ("count", (long)diff));
        long minutes = (long)(diff / 60);
        if (minutes < 60) return loc.T("format.relative_time.minutes", ("count", minutes));
        long hours = minutes / 60;
        if (hours < 24) return loc.T("format.relative_time.hours", ("count", hours));
        long days = hours / 24;
        if (days < 7) return loc.T("format.relative_time.days", ("count", days));
        long weeks = days / 7;
        if (weeks < 4) return loc.T("format.relative_time.weeks", ("count", weeks));
        long months = days / 30;
        if (months < 12) return loc.T("format.relative_time.months", ("count", months));
        return loc.T("format.relative_time.years", ("count", days / 365));
    }

    // ---------------------------------------------------------------------------------
    // Paths
    // ---------------------------------------------------------------------------------

    public static string NormalizePathForCompare(string? path)
    {
        if (string.IsNullOrEmpty(path)) return "";
        var unified = Separator == '\\' ? path.Replace('/', '\\') : path.Replace('\\', '/');
        var trimmed = unified.TrimEnd('\\', '/');
        return Separator == '\\' ? trimmed.ToLowerInvariant() : trimmed;
    }

    public static bool IsWithinRootPath(string? path, string? root)
    {
        var p = NormalizePathForCompare(path);
        var r = NormalizePathForCompare(root);
        if (p.Length == 0 || r.Length == 0) return false;
        return p == r || p.StartsWith(r + Separator, StringComparison.Ordinal);
    }

    public static string FolderName(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        int idx = trimmed.LastIndexOfAny(['\\', '/']);
        return idx < 0 ? trimmed : trimmed[(idx + 1)..];
    }

    public static string FolderPath(string? filePath)
    {
        if (string.IsNullOrEmpty(filePath)) return "";
        int idx = filePath.LastIndexOf(Separator);
        return idx < 0 ? "" : filePath[..idx];
    }

    public static List<(string Label, string Path)> FolderBreadcrumbs(string folderPath, string rootPath = "", string rootLabel = "")
    {
        if (string.IsNullOrEmpty(folderPath)) return [];
        if (string.IsNullOrEmpty(rootPath) || !IsWithinRootPath(folderPath, rootPath))
            return [(FolderName(folderPath), folderPath)];
        var root = rootPath.TrimEnd('\\', '/');
        var items = new List<(string, string)> { (string.IsNullOrEmpty(rootLabel) ? FolderName(root) : rootLabel, root) };
        var current = root;
        foreach (var segment in folderPath[root.Length..].Split(Separator, StringSplitOptions.RemoveEmptyEntries))
        {
            current = current + Separator + segment;
            items.Add((segment, current));
        }
        return items;
    }

    public static string FolderBreadcrumb(string folderPath, string rootPath = "", string rootLabel = "") =>
        string.Join(" > ", FolderBreadcrumbs(folderPath, rootPath, rootLabel).Select(i => i.Label));

    public static string CountryName(string? cc)
    {
        if (string.IsNullOrEmpty(cc)) return "";
        try
        {
            var region = new RegionInfo(cc);
            return Loc.Instance.Language == "en" ? region.EnglishName : region.NativeName;
        }
        catch { return cc; }
    }

    public static int SlideShowIntervalSeconds(int index) => index switch { 0 => 1, 1 => 3, 2 => 5, 3 => 10, 4 => 15, 5 => 30, _ => 1 };
}
