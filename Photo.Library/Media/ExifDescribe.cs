using System.Globalization;
using System.Text;

namespace Photo.Library.Media;

/// <summary>One readable metadata entry.</summary>
/// <param name="Group">Image, Photo, GPS, Interoperability or Thumbnail.</param>
public sealed record ExifEntry(string Group, string Name, string Value);

/// <summary>
/// Turns every parsed EXIF field into a named, human-readable entry (tag names and value
/// meanings follow the EXIF 2.32 / TIFF 6 specifications).
/// </summary>
public static class ExifDescribe
{
    /// <summary>
    /// Metadata of a file for the info panel's expanded list: every tag except those the panel's
    /// summary rows already show, with redundant tags dropped and paired tags merged.
    /// </summary>
    public static List<ExifEntry> DetailsForFile(string filePath)
    {
        try { return Details(ExifReader.ReadPermissive(filePath)); }
        catch { return []; }
    }

    sealed record Item(string Group, (ExifContext, ushort) Key, string Name, string Value);

    static List<Item> Collect(ExifData? exif)
    {
        var list = new List<Item>();
        if (exif is null) return list;
        foreach (var field in exif.Fields)
        {
            var tag = field.Tag;
            if (Pointers.Contains((tag.Context, tag.Number))) continue;
            string group = field.Ifd > 0 ? "Thumbnail" : tag.Context switch
            {
                ExifContext.Exif => "Photo",
                ExifContext.Gps => "GPS",
                ExifContext.Interop => "Interoperability",
                _ => "Image",
            };
            var key = Resolve(tag.Context, tag.Number);
            var name = Names.GetValueOrDefault(key)
                       ?? $"{(tag.Context == ExifContext.Gps ? "GPS tag" : "Tag")} 0x{tag.Number:x4}";
            string value;
            try { value = Format(exif, field); }
            catch { value = ""; }
            if (value.Length > 0) list.Add(new Item(group, key, name, value));
        }
        // Group by section (stable, so each section keeps the file's tag order).
        return list.OrderBy(e => Array.IndexOf(GroupOrder, e.Group)).ToList();
    }

    static (ExifContext, ushort) Tf(ushort n) => (ExifContext.Tiff, n);
    static (ExifContext, ushort) Ex(ushort n) => (ExifContext.Exif, n);
    static (ExifContext, ushort) Gp(ushort n) => (ExifContext.Gps, n);

    /// <summary>Tags the panel's summary rows show (camera, lens, capture settings, …).</summary>
    static readonly HashSet<(ExifContext, ushort)> Summarized =
    [
        Tf(0x010e), Tf(0x010f), Tf(0x0110), Tf(0x0131), Tf(0x013b), Tf(0x8298),
        Ex(0x829a), Ex(0x829d), Ex(0x8827), Ex(0x9003), Ex(0x9204), Ex(0x9209), Ex(0x920a), Ex(0xa433), Ex(0xa434),
        Gp(0x0001), Gp(0x0002), Gp(0x0003), Gp(0x0004), Gp(0x0005), Gp(0x0006),
    ];

    /// <summary>Tags that restate another value: APEX shutter/aperture (= exposure time / f-number) and pixel size (= dimensions).</summary>
    static readonly HashSet<(ExifContext, ushort)> Redundant =
    [
        Ex(0x9201), Ex(0x9202), Ex(0xa002), Ex(0xa003), Tf(0x0100), Tf(0x0101),
    ];

    public static List<ExifEntry> Details(ExifData? exif)
    {
        var all = Collect(exif);
        string? Val((ExifContext, ushort) key) => all.FirstOrDefault(e => e.Group != "Thumbnail" && e.Key == key)?.Value;
        var taken = Val(Ex(0x9003));
        var result = new List<ExifEntry>();
        var seen = new HashSet<(string, string)>();
        var handled = new HashSet<(ExifContext, ushort)>();

        void Add(string group, string name, string value)
        {
            if (value.Length > 0 && seen.Add((name, value))) result.Add(new ExifEntry(group, name, value));
        }

        foreach (var e in all)
        {
            // The thumbnail IFD only describes the embedded preview image.
            if (e.Group == "Thumbnail") continue;
            if (Summarized.Contains(e.Key) || Redundant.Contains(e.Key) || handled.Contains(e.Key)) continue;
            switch (e.Key)
            {
                // Modified / digitized dates add nothing when equal to the capture date.
                case (ExifContext.Tiff, 0x0132) or (ExifContext.Exif, 0x9004) when e.Value == taken:
                    continue;
                // Sub-second times of 0 are padding.
                case (ExifContext.Exif, 0x9290 or 0x9291 or 0x9292) when e.Value.Trim('0', ' ', '.').Length == 0:
                    continue;
                case (ExifContext.Tiff, 0x011a or 0x011b or 0x0128):
                    handled.UnionWith([Tf(0x011a), Tf(0x011b), Tf(0x0128)]);
                    Add(e.Group, "Resolution", Resolution(Val(Tf(0x011a)), Val(Tf(0x011b)), Val(Tf(0x0128))));
                    continue;
                case (ExifContext.Exif, 0xa20e or 0xa20f or 0xa210):
                    handled.UnionWith([Ex(0xa20e), Ex(0xa20f), Ex(0xa210)]);
                    Add(e.Group, "Focal plane resolution", Resolution(Val(Ex(0xa20e)), Val(Ex(0xa20f)), Val(Ex(0xa210))));
                    continue;
                case (ExifContext.Exif, 0x9010 or 0x9011 or 0x9012):
                {
                    handled.UnionWith([Ex(0x9010), Ex(0x9011), Ex(0x9012)]);
                    var zones = new[] { Ex(0x9011), Ex(0x9010), Ex(0x9012) }.Select(Val).OfType<string>().Distinct().ToList();
                    if (zones.Count == 1) Add(e.Group, "Time zone", zones[0]);
                    else
                    {
                        if (Val(Ex(0x9011)) is { } o) Add(e.Group, "Time zone (original)", o);
                        if (Val(Ex(0x9010)) is { } m) Add(e.Group, "Time zone", m);
                        if (Val(Ex(0x9012)) is { } d) Add(e.Group, "Time zone (digitized)", d);
                    }
                    continue;
                }
            }
            Add(e.Group, e.Name, e.Value);
        }
        return result;
    }

    /// <summary>"72 dpi", or "4438 × 4446 per inch" when X and Y differ.</summary>
    static string Resolution(string? x, string? y, string? unit)
    {
        if (x is null && y is null) return "";
        var xy = x == y || y is null ? x! : x is null ? y : $"{x} × {y}";
        return unit switch
        {
            "inches" => xy + (x == y || y is null || x is null ? " dpi" : " per inch"),
            "cm" => xy + " per cm",
            "mm" => xy + " per mm",
            "µm" => xy + " per µm",
            _ => xy,
        };
    }

    static readonly string[] GroupOrder = ["Image", "Photo", "GPS", "Interoperability", "Thumbnail"];

    /// <summary>
    /// Some writers put EXIF-IFD tags in IFD0 (or TIFF tags in the EXIF IFD); interpret a tag
    /// with the other directory's meaning when its own has none.
    /// </summary>
    static (ExifContext, ushort) Resolve(ExifContext context, ushort number)
    {
        if (context == ExifContext.Gps || Names.ContainsKey((context, number))) return (context, number);
        foreach (var other in new[] { ExifContext.Exif, ExifContext.Tiff, ExifContext.Interop })
            if (other != context && Names.ContainsKey((other, number))) return (other, number);
        return (context, number);
    }

    static readonly HashSet<(ExifContext, ushort)> Pointers =
    [
        (ExifContext.Tiff, 0x8769), (ExifContext.Tiff, 0x8825), (ExifContext.Exif, 0xa005),
    ];

    // ---------------------------------------------------------------------------------
    // Value formatting
    // ---------------------------------------------------------------------------------

    static string Format(ExifData exif, ExifField field)
    {
        var v = field.Value;
        var key = Resolve(field.Tag.Context, field.Tag.Number);
        // Single-byte UNDEFINED values (FileSource, SceneType) are codes too.
        uint? u = v.GetUInt(0) ?? (v.Type == 7 && v.Bytes is [var b] ? b : null);

        if (Enums.TryGetValue(key, out var map) && u is { } code)
            return map.TryGetValue(code, out var meaning) ? meaning : $"Unknown ({code})";

        switch (key)
        {
            case (ExifContext.Exif, 0x9209): return Flash(u);
            case (ExifContext.Exif, 0x829a): return ExposureTime(v);
            case (ExifContext.Exif, 0x829d): return Num(v) is { } fn ? "f/" + Trim(fn, 1) : Default(v);
            case (ExifContext.Exif, 0x920a): return Num(v) is { } fl ? Trim(fl, 2) + " mm" : Default(v);
            case (ExifContext.Exif, 0xa405): return u is { } f35 ? f35 == 0 ? "Unknown" : f35 + " mm" : Default(v);
            case (ExifContext.Exif, 0x9204): return Num(v) is { } eb ? (eb > 0 ? "+" : "") + Trim(eb, 2) + " EV" : Default(v);
            case (ExifContext.Exif, 0x9202):
            case (ExifContext.Exif, 0x9205): return Num(v) is { } apex ? $"{Trim(apex, 2)} (f/{Trim(Math.Pow(2, apex / 2), 1)})" : Default(v);
            case (ExifContext.Exif, 0x9201):
                if (Num(v) is { } tv) { double s = Math.Pow(2, -tv); return $"{Trim(tv, 2)} ({(s < 1 ? "1/" + Trim(1 / s, 0) : Trim(s, 1))} s)"; }
                return Default(v);
            case (ExifContext.Exif, 0x9203): return Num(v) is { } bv ? Trim(bv, 2) + " EV" : Default(v);
            case (ExifContext.Exif, 0x9206): return Num(v) is { } sd ? double.IsInfinity(sd) || sd > 1e9 ? "Infinity" : Trim(sd, 2) + " m" : Default(v);
            case (ExifContext.Exif, 0xa404): return Num(v) is { } dz ? dz == 0 ? "Not used" : Trim(dz, 2) + "x" : Default(v);
            case (ExifContext.Exif, 0xa432): return LensSpec(v);
            case (ExifContext.Exif, 0x9000):
            case (ExifContext.Exif, 0xa000):
            case (ExifContext.Interop, 0x0002): return Version(v);
            case (ExifContext.Exif, 0x9101): return ComponentsConfiguration(v);
            case (ExifContext.Exif, 0x9286): return UserComment(v);
            case (ExifContext.Exif, 0x927c): return $"({v.Count:N0} bytes)";
            case (ExifContext.Exif, 0x8827): return v.Type == 3 && v.Shorts is { Length: > 0 } iso ? string.Join(", ", iso) : Default(v);
            case (ExifContext.Tiff, 0x011a):
            case (ExifContext.Tiff, 0x011b):
            case (ExifContext.Exif, 0xa20e):
            case (ExifContext.Exif, 0xa20f): return Num(v) is { } res ? Trim(res, 2) : Default(v);
            case (ExifContext.Tiff, 0x9c9b):
            case (ExifContext.Tiff, 0x9c9c):
            case (ExifContext.Tiff, 0x9c9d):
            case (ExifContext.Tiff, 0x9c9e):
            case (ExifContext.Tiff, 0x9c9f): return Ucs2(v);
            case (ExifContext.Gps, 0x0000): return Version(v, dotted: true);
            case (ExifContext.Gps, 0x0002):
            case (ExifContext.Gps, 0x0004):
            case (ExifContext.Gps, 0x0014):
            case (ExifContext.Gps, 0x0016): return Dms(v);
            case (ExifContext.Gps, 0x0006): return Num(v) is { } alt ? Trim(alt, 1) + " m" : Default(v);
            case (ExifContext.Gps, 0x0007): return GpsTime(v);
            case (ExifContext.Gps, 0x000d): return Num(v) is { } spd ? Trim(spd, 2) : Default(v);
            case (ExifContext.Gps, 0x000f):
            case (ExifContext.Gps, 0x0011):
            case (ExifContext.Gps, 0x0018): return Num(v) is { } deg ? Trim(deg, 2) + "°" : Default(v);
            case (ExifContext.Gps, 0x001b):
            case (ExifContext.Gps, 0x001c): return UserComment(v);
        }
        return Default(v);
    }

    /// <summary>Plain value: text, numbers or a short hex dump.</summary>
    static string Default(ExifValue v)
    {
        switch (v.Type)
        {
            case 2:
                return string.Join(" / ", (v.Ascii ?? []).Select(s => ExifReader.DecodeText(s.AsSpan(0, Array.IndexOf(s, (byte)0) is var n and >= 0 ? n : s.Length)).Trim())
                    .Where(s => s.Length > 0));
            case 5: return string.Join(", ", v.Rationals!.Select(r => Trim(r.Denom == 0 ? 0 : r.ToF64(), 4)));
            case 10: return string.Join(", ", v.SRationals!.Select(r => Trim(r.Denom == 0 ? 0 : r.ToF64(), 4)));
            case 1: case 7:
            {
                var bytes = v.Bytes ?? [];
                // UNDEFINED data that is really text.
                if (bytes.Length > 0 && bytes.All(b => b == 0 || b is >= 0x20 and < 0x7f))
                    return Encoding.ASCII.GetString(bytes).TrimEnd('\0').Trim();
                return bytes.Length <= 16 ? string.Join(" ", bytes.Select(b => b.ToString("x2"))) : $"({bytes.Length:N0} bytes)";
            }
            case 3: return string.Join(", ", v.Shorts!);
            case 4: return string.Join(", ", v.Longs!);
            case 6: return string.Join(", ", (v.Bytes ?? []).Select(b => (sbyte)b));
            case 8: return string.Join(", ", v.SShorts!);
            case 9: return string.Join(", ", v.SLongs!);
            case 11: return string.Join(", ", v.Floats!.Select(f => Trim(f, 4)));
            case 12: return string.Join(", ", v.Doubles!.Select(d => Trim(d, 4)));
        }
        return "";
    }

    static double? Num(ExifValue v) => v.Type switch
    {
        5 when v.Rationals is [var r, ..] => r.Denom == 0 ? null : r.ToF64(),
        10 when v.SRationals is [var r, ..] => r.Denom == 0 ? null : r.ToF64(),
        3 when v.Shorts is [var s, ..] => s,
        4 when v.Longs is [var l, ..] => l,
        11 when v.Floats is [var f, ..] => f,
        12 when v.Doubles is [var d, ..] => d,
        _ => null,
    };

    static string Trim(double d, int decimals) =>
        Math.Round(d, decimals).ToString("0." + new string('#', Math.Max(decimals, 0)), CultureInfo.InvariantCulture);

    static string ExposureTime(ExifValue v)
    {
        if (v.Type == 5 && v.Rationals is [var r, ..] && r.Denom != 0 && r.Num != 0)
            return r.Num >= r.Denom ? Trim(r.ToF64(), 1) + " s" : "1/" + Trim((double)r.Denom / r.Num, 0) + " s";
        return Default(v);
    }

    static string Flash(uint? code)
    {
        if (code is not { } c) return "";
        if ((c & 0x20) != 0) return "No flash function";
        var parts = new List<string> { (c & 1) != 0 ? "Fired" : "Did not fire" };
        switch ((c >> 3) & 3)
        {
            case 1: parts.Add("compulsory"); break;
            case 2: parts.Add("suppressed"); break;
            case 3: parts.Add("auto"); break;
        }
        switch ((c >> 1) & 3)
        {
            case 2: parts.Add("return not detected"); break;
            case 3: parts.Add("return detected"); break;
        }
        if ((c & 0x40) != 0) parts.Add("red-eye reduction");
        return string.Join(", ", parts);
    }

    static string Version(ExifValue v, bool dotted = false)
    {
        var bytes = v.Bytes ?? [];
        if (dotted) return string.Join(".", bytes);
        var text = Encoding.ASCII.GetString(bytes).TrimEnd('\0');
        // "0230" → "2.30"
        return text.Length == 4 && text.All(char.IsDigit) ? $"{int.Parse(text[..2], CultureInfo.InvariantCulture)}.{text[2..]}" : text;
    }

    static string ComponentsConfiguration(ExifValue v)
    {
        string[] names = ["-", "Y", "Cb", "Cr", "R", "G", "B"];
        return string.Join(" ", (v.Bytes ?? []).Select(b => b < names.Length ? names[b] : "?"));
    }

    /// <summary>UserComment: an 8-byte character code followed by the text.</summary>
    static string UserComment(ExifValue v)
    {
        var bytes = v.Bytes ?? [];
        if (v.Type == 2) return Default(v);
        if (bytes.Length < 8) return "";
        var code = Encoding.ASCII.GetString(bytes, 0, 8).TrimEnd('\0', ' ');
        var body = bytes.AsSpan(8);
        string text = code switch
        {
            "UNICODE" => (body.Length >= 2 && body[0] == 0 ? Encoding.BigEndianUnicode : Encoding.Unicode).GetString(body),
            "JIS" => Encoding.Latin1.GetString(body),
            _ => ExifReader.DecodeText(body),
        };
        return text.Replace("\0", "").Trim();
    }

    /// <summary>Windows XP tags: UCS-2 little endian in a BYTE array.</summary>
    static string Ucs2(ExifValue v) => Encoding.Unicode.GetString(v.Bytes ?? []).TrimEnd('\0').Trim();

    static double[]? Rationals(ExifValue v) => v.Type switch
    {
        5 => v.Rationals!.Select(r => r.Denom == 0 ? 0 : r.ToF64()).ToArray(),
        10 => v.SRationals!.Select(r => r.Denom == 0 ? 0 : r.ToF64()).ToArray(),
        _ => null,
    };

    static string Dms(ExifValue v)
    {
        if (Rationals(v) is not { Length: > 0 } d) return Default(v);
        double deg = Math.Abs(d[0]), min = d.Length > 1 ? Math.Abs(d[1]) : 0, sec = d.Length > 2 ? Math.Abs(d[2]) : 0;
        // Fold fractional degrees/minutes into the next unit for a canonical display.
        double total = deg + min / 60 + sec / 3600;
        int D = (int)Math.Floor(total);
        double rem = (total - D) * 60;
        int M = (int)Math.Floor(rem);
        double S = (rem - M) * 60;
        return $"{D}° {M}' {S.ToString("0.##", CultureInfo.InvariantCulture)}\" ({total.ToString("0.######", CultureInfo.InvariantCulture)})";
    }

    static string GpsTime(ExifValue v)
    {
        if (Rationals(v) is not { Length: 3 } t) return Default(v);
        return $"{(int)t[0]:00}:{(int)t[1]:00}:{t[2].ToString("00.##", CultureInfo.InvariantCulture)} UTC";
    }

    static string LensSpec(ExifValue v)
    {
        if (Rationals(v) is not { Length: 4 } s) return Default(v);
        string focal = s[0] == s[1] || s[1] == 0 ? Trim(s[0], 1) + " mm" : $"{Trim(s[0], 1)}-{Trim(s[1], 1)} mm";
        if (s[2] == 0 && s[3] == 0) return focal;
        string ap = s[2] == s[3] || s[3] == 0 ? "f/" + Trim(s[2], 1) : $"f/{Trim(s[2], 1)}-{Trim(s[3], 1)}";
        return focal + " " + ap;
    }

    // ---------------------------------------------------------------------------------
    // Tag names
    // ---------------------------------------------------------------------------------

    static readonly Dictionary<(ExifContext, ushort), string> Names = BuildNames();

    static Dictionary<(ExifContext, ushort), string> BuildNames()
    {
        var d = new Dictionary<(ExifContext, ushort), string>();
        void T(ushort n, string s) => d[(ExifContext.Tiff, n)] = s;
        void E(ushort n, string s) => d[(ExifContext.Exif, n)] = s;
        void G(ushort n, string s) => d[(ExifContext.Gps, n)] = s;
        void I(ushort n, string s) => d[(ExifContext.Interop, n)] = s;

        T(0x00fe, "New subfile type"); T(0x0100, "Image width"); T(0x0101, "Image height");
        T(0x0102, "Bits per sample"); T(0x0103, "Compression"); T(0x0106, "Photometric interpretation");
        T(0x010e, "Image description"); T(0x010f, "Make"); T(0x0110, "Model"); T(0x0111, "Strip offsets");
        T(0x0112, "Orientation"); T(0x0115, "Samples per pixel"); T(0x0116, "Rows per strip");
        T(0x0117, "Strip byte counts"); T(0x011a, "X resolution"); T(0x011b, "Y resolution");
        T(0x011c, "Planar configuration"); T(0x0128, "Resolution unit"); T(0x012d, "Transfer function");
        T(0x0131, "Software"); T(0x0132, "Date/time modified"); T(0x013b, "Artist"); T(0x013c, "Host computer");
        T(0x013e, "White point"); T(0x013f, "Primary chromaticities"); T(0x0201, "Thumbnail offset");
        T(0x0202, "Thumbnail length"); T(0x0211, "YCbCr coefficients"); T(0x0212, "YCbCr sub-sampling");
        T(0x0213, "YCbCr positioning"); T(0x0214, "Reference black/white"); T(0x02bc, "XMP packet");
        T(0x4746, "Rating"); T(0x4749, "Rating percent"); T(0x8298, "Copyright"); T(0x83bb, "IPTC-NAA");
        T(0x8649, "Photoshop settings"); T(0x8773, "ICC profile"); T(0x9c9b, "Windows title");
        T(0x9c9c, "Windows comment"); T(0x9c9d, "Windows author"); T(0x9c9e, "Windows keywords");
        T(0x9c9f, "Windows subject"); T(0xa401, "Custom rendered"); T(0xc4a5, "Print image matching");
        T(0xea1c, "Padding");

        E(0x829a, "Exposure time"); E(0x829d, "F-number"); E(0x8822, "Exposure program");
        E(0x8824, "Spectral sensitivity"); E(0x8827, "ISO"); E(0x8828, "OECF"); E(0x8830, "Sensitivity type");
        E(0x8831, "Standard output sensitivity"); E(0x8833, "ISO speed"); E(0x8832, "Recommended exposure index");
        E(0x9000, "EXIF version"); E(0x9003, "Date/time original"); E(0x9004, "Date/time digitized");
        E(0x9010, "Time zone"); E(0x9011, "Time zone (original)"); E(0x9012, "Time zone (digitized)");
        E(0x9101, "Components configuration"); E(0x9102, "Compressed bits per pixel");
        E(0x9201, "Shutter speed value"); E(0x9202, "Aperture value"); E(0x9203, "Brightness value");
        E(0x9204, "Exposure bias"); E(0x9205, "Max aperture value"); E(0x9206, "Subject distance");
        E(0x9207, "Metering mode"); E(0x9208, "Light source"); E(0x9209, "Flash"); E(0x920a, "Focal length");
        E(0x9214, "Subject area"); E(0x927c, "Maker note"); E(0x9286, "User comment");
        E(0x9290, "Subsec time"); E(0x9291, "Subsec time original"); E(0x9292, "Subsec time digitized");
        E(0xa000, "FlashPix version"); E(0xa001, "Color space"); E(0xa002, "Pixel width");
        E(0xa003, "Pixel height"); E(0xa004, "Related sound file"); E(0xa20b, "Flash energy");
        E(0xa20e, "Focal plane X resolution"); E(0xa20f, "Focal plane Y resolution");
        E(0xa210, "Focal plane resolution unit"); E(0xa214, "Subject location"); E(0xa215, "Exposure index");
        E(0xa217, "Sensing method"); E(0xa300, "File source"); E(0xa301, "Scene type"); E(0xa302, "CFA pattern");
        E(0xa401, "Custom rendered"); E(0xa402, "Exposure mode"); E(0xa403, "White balance");
        E(0xa404, "Digital zoom ratio"); E(0xa405, "Focal length (35mm)"); E(0xa406, "Scene capture type");
        E(0xa407, "Gain control"); E(0xa408, "Contrast"); E(0xa409, "Saturation"); E(0xa40a, "Sharpness");
        E(0xa40b, "Device setting description"); E(0xa40c, "Subject distance range"); E(0xa420, "Image unique ID");
        E(0xa430, "Camera owner"); E(0xa431, "Body serial number"); E(0xa432, "Lens specification");
        E(0xa433, "Lens make"); E(0xa434, "Lens model"); E(0xa435, "Lens serial number");
        E(0xa460, "Composite image"); E(0xa500, "Gamma"); E(0xea1c, "Padding"); E(0xea1d, "Offset schema");

        G(0x0000, "GPS version"); G(0x0001, "Latitude ref"); G(0x0002, "Latitude"); G(0x0003, "Longitude ref");
        G(0x0004, "Longitude"); G(0x0005, "Altitude ref"); G(0x0006, "Altitude"); G(0x0007, "Time stamp");
        G(0x0008, "Satellites"); G(0x0009, "Receiver status"); G(0x000a, "Measure mode"); G(0x000b, "DOP");
        G(0x000c, "Speed ref"); G(0x000d, "Speed"); G(0x000e, "Track ref"); G(0x000f, "Track");
        G(0x0010, "Image direction ref"); G(0x0011, "Image direction"); G(0x0012, "Map datum");
        G(0x0013, "Destination latitude ref"); G(0x0014, "Destination latitude");
        G(0x0015, "Destination longitude ref"); G(0x0016, "Destination longitude");
        G(0x0017, "Destination bearing ref"); G(0x0018, "Destination bearing");
        G(0x0019, "Destination distance ref"); G(0x001a, "Destination distance");
        G(0x001b, "Processing method"); G(0x001c, "Area information"); G(0x001d, "Date stamp");
        G(0x001e, "Differential"); G(0x001f, "Horizontal positioning error");

        I(0x0001, "Interoperability index"); I(0x0002, "Interoperability version");
        I(0x1000, "Related image file format"); I(0x1001, "Related image width"); I(0x1002, "Related image height");
        return d;
    }

    // ---------------------------------------------------------------------------------
    // Enumerated values
    // ---------------------------------------------------------------------------------

    static readonly Dictionary<(ExifContext, ushort), Dictionary<uint, string>> Enums = new()
    {
        [(ExifContext.Tiff, 0x0103)] = new() { [1] = "Uncompressed", [6] = "JPEG (old-style)", [7] = "JPEG" },
        [(ExifContext.Tiff, 0x0106)] = new() { [2] = "RGB", [6] = "YCbCr" },
        [(ExifContext.Tiff, 0x0112)] = new()
        {
            [1] = "Normal", [2] = "Mirrored horizontal", [3] = "Rotated 180°", [4] = "Mirrored vertical",
            [5] = "Mirrored horizontal, rotated 270° CW", [6] = "Rotated 90° CW",
            [7] = "Mirrored horizontal, rotated 90° CW", [8] = "Rotated 270° CW",
        },
        [(ExifContext.Tiff, 0x011c)] = new() { [1] = "Chunky", [2] = "Planar" },
        [(ExifContext.Tiff, 0x0128)] = new() { [1] = "None", [2] = "inches", [3] = "cm" },
        [(ExifContext.Tiff, 0x0213)] = new() { [1] = "Centered", [2] = "Co-sited" },
        [(ExifContext.Exif, 0x8822)] = new()
        {
            [0] = "Not defined", [1] = "Manual", [2] = "Normal program", [3] = "Aperture priority",
            [4] = "Shutter priority", [5] = "Creative program", [6] = "Action program",
            [7] = "Portrait mode", [8] = "Landscape mode",
        },
        [(ExifContext.Exif, 0x8830)] = new()
        {
            [0] = "Unknown", [1] = "Standard output sensitivity", [2] = "Recommended exposure index",
            [3] = "ISO speed", [4] = "SOS and REI", [5] = "SOS and ISO speed", [6] = "REI and ISO speed",
            [7] = "SOS, REI and ISO speed",
        },
        [(ExifContext.Exif, 0x9207)] = new()
        {
            [0] = "Unknown", [1] = "Average", [2] = "Center-weighted average", [3] = "Spot",
            [4] = "Multi-spot", [5] = "Pattern", [6] = "Partial", [255] = "Other",
        },
        [(ExifContext.Exif, 0x9208)] = new()
        {
            [0] = "Unknown", [1] = "Daylight", [2] = "Fluorescent", [3] = "Tungsten", [4] = "Flash",
            [9] = "Fine weather", [10] = "Cloudy", [11] = "Shade", [12] = "Daylight fluorescent",
            [13] = "Day white fluorescent", [14] = "Cool white fluorescent", [15] = "White fluorescent",
            [16] = "Warm white fluorescent", [17] = "Standard light A", [18] = "Standard light B",
            [19] = "Standard light C", [20] = "D55", [21] = "D65", [22] = "D75", [23] = "D50",
            [24] = "ISO studio tungsten", [255] = "Other",
        },
        [(ExifContext.Exif, 0xa001)] = new() { [1] = "sRGB", [2] = "Adobe RGB", [0xfffd] = "Wide gamut RGB", [0xfffe] = "ICC profile", [0xffff] = "Uncalibrated" },
        [(ExifContext.Exif, 0xa210)] = new() { [1] = "None", [2] = "inches", [3] = "cm", [4] = "mm", [5] = "µm" },
        [(ExifContext.Exif, 0xa217)] = new()
        {
            [1] = "Not defined", [2] = "One-chip color area", [3] = "Two-chip color area",
            [4] = "Three-chip color area", [5] = "Color sequential area", [7] = "Trilinear",
            [8] = "Color sequential linear",
        },
        [(ExifContext.Exif, 0xa300)] = new() { [0] = "Other", [1] = "Film scanner (transparent)", [2] = "Film scanner (reflex)", [3] = "Digital camera" },
        [(ExifContext.Exif, 0xa301)] = new() { [1] = "Directly photographed" }, // other values are non-standard
        [(ExifContext.Exif, 0xa401)] = new() { [0] = "Normal", [1] = "Custom", [2] = "HDR (no original saved)", [3] = "HDR (original saved)", [4] = "Original (for HDR)", [6] = "Panorama", [7] = "Portrait HDR", [8] = "Portrait" },
        [(ExifContext.Tiff, 0xa401)] = new() { [0] = "Normal", [1] = "Custom" },
        [(ExifContext.Exif, 0xa402)] = new() { [0] = "Auto", [1] = "Manual", [2] = "Auto bracket" },
        [(ExifContext.Exif, 0xa403)] = new() { [0] = "Auto", [1] = "Manual" },
        [(ExifContext.Exif, 0xa406)] = new() { [0] = "Standard", [1] = "Landscape", [2] = "Portrait", [3] = "Night scene" },
        [(ExifContext.Exif, 0xa407)] = new() { [0] = "None", [1] = "Low gain up", [2] = "High gain up", [3] = "Low gain down", [4] = "High gain down" },
        [(ExifContext.Exif, 0xa408)] = new() { [0] = "Normal", [1] = "Soft", [2] = "Hard" },
        [(ExifContext.Exif, 0xa409)] = new() { [0] = "Normal", [1] = "Low", [2] = "High" },
        [(ExifContext.Exif, 0xa40a)] = new() { [0] = "Normal", [1] = "Soft", [2] = "Hard" },
        [(ExifContext.Exif, 0xa40c)] = new() { [0] = "Unknown", [1] = "Macro", [2] = "Close view", [3] = "Distant view" },
        [(ExifContext.Exif, 0xa460)] = new() { [0] = "Unknown", [1] = "Not composite", [2] = "General composite", [3] = "Composite captured while shooting" },
        [(ExifContext.Gps, 0x0005)] = new() { [0] = "Above sea level", [1] = "Below sea level" },
        [(ExifContext.Gps, 0x001e)] = new() { [0] = "No correction", [1] = "Differential corrected" },
    };
}
