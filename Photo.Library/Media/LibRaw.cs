using System.Globalization;
using ImageMagick;

namespace Photo.Library.Media;

/// <summary>Metadata extracted from a RAW file.</summary>
public sealed class RawMeta
{
    public string? Make { get; set; }
    public string? Model { get; set; }
    public string? Software { get; set; }
    public string? Artist { get; set; }
    public string? Description { get; set; }
    public DateTimeOffset? Timestamp { get; set; }
    public string? IsoSpeed { get; set; }
    public string? Shutter { get; set; }
    public string? Aperture { get; set; }
    public string? FocalLen { get; set; }
    public string? FlashUsed { get; set; }
    public string? LensMake { get; set; }
    public string? LensModel { get; set; }
}

/// <summary>Small owned metadata snapshot; never retains a decoder or pixel buffer.</summary>
public sealed class RawInfo
{
    public (long Width, long Height)? Dimensions { get; set; }
    public RawMeta Meta { get; set; } = new();
}

/// <summary>
/// RAW decoding through ImageMagick's LibRaw delegate (the original linked LibRaw directly).
/// A ping reads dimensions, LibRaw's metadata properties and the embedded preview without
/// demosaicing; a full read renders the RAW.
/// </summary>
public static class LibRaw
{
    public static bool IsTiffPath(string path) => Utils.AsciiLower(Utils.GetFileExtension(path) ?? "") is "tif" or "tiff";

    sealed class PingResult
    {
        public uint Width, Height;
        public byte[]? Thumbnail;
        public Dictionary<string, string> Props = [];
    }

    static PingResult Ping(string path)
    {
        var settings = new MagickReadSettings();
        settings.SetDefine(MagickFormat.Dng, "read-thumbnail", "true");
        using var img = new MagickImage();
        try { img.Ping(path, settings); }
        catch (MagickException e) { throw new PhotoLibraryException($"Failed to open RAW file with LibRaw: {e.Message}"); }
        var result = new PingResult { Width = img.Width, Height = img.Height };
        try { result.Thumbnail = img.GetProfile("dng:thumbnail")?.ToByteArray(); } catch { }
        foreach (var name in img.AttributeNames)
            if (name.StartsWith("dng:", StringComparison.Ordinal) && img.GetAttribute(name) is { } v) result.Props[name] = v;
        return result;
    }

    /// <summary>LibRaw sizes.flip mapped to an EXIF orientation value.</summary>
    static int? RawFlipToExifOrientation(int flip) => flip switch
    {
        0 or 360 => 1,
        3 or 180 => 3,
        5 or 270 => 8,
        6 or 90 => 6,
        _ => null,
    };

    /// <summary>Camera orientation of the RAW data, from its TIFF/EXIF structure.</summary>
    static int RawOrientation(string path)
    {
        var data = ExifReader.ReadPrefix(path, 256 * 1024);
        if (data is null) return 1;
        var exif = ExifReader.ReadFromBytesPermissive(data);
        return exif?.GetField(ExifTag.Orientation)?.Value.GetUInt(0) is { } o and >= 1 and <= 8 ? (int)o : 1;
    }

    static int OrientationToFlip(int orientation) => orientation switch { 3 => 3, 6 => 6, 8 => 5, _ => 0 };

    /// <summary>Display dimensions (after rotation, like adjust_sizes_info_only) and LibRaw flip.</summary>
    public static (long Width, long Height, int Flip) GetRawDimensionsWithFlip(string path)
    {
        var ping = Ping(path);
        if (ping.Width == 0 || ping.Height == 0) throw new PhotoLibraryException("LibRaw resolved empty RAW dimensions");
        int orientation = RawOrientation(path);
        long w = ping.Width, h = ping.Height;
        if (orientation is 5 or 6 or 7 or 8) (w, h) = (h, w);
        return (w, h, OrientationToFlip(orientation));
    }

    public static (long Width, long Height) GetRawDimensions(string path)
    {
        var (w, h, _) = GetRawDimensionsWithFlip(path);
        return (w, h);
    }

    public static RawInfo GetRawInfo(string path)
    {
        var ping = Ping(path);
        (long, long)? dims = null;
        if (ping.Width > 0 && ping.Height > 0)
        {
            long w = ping.Width, h = ping.Height;
            if (RawOrientation(path) is 5 or 6 or 7 or 8) (w, h) = (h, w);
            dims = (w, h);
        }
        return new RawInfo { Dimensions = dims, Meta = MetaFrom(path, ping) };
    }

    public static RawMeta GetRawMeta(string path) => MetaFrom(path, Ping(path));

    static string? Prop(PingResult ping, string key) =>
        ping.Props.TryGetValue(key, out var v) && v.Trim().Length > 0 ? v.Trim() : null;

    static float? PropFloat(PingResult ping, string key)
    {
        if (Prop(ping, key) is not { } s) return null;
        s = s.Split(' ')[0];
        return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : null;
    }

    /// <summary>
    /// Build LibRaw-style metadata. Numeric capture settings are read from any TIFF/EXIF block
    /// in the file header (CR3 and friends keep them in secondary blocks); ImageMagick's
    /// LibRaw properties fill the remaining text fields.
    /// </summary>
    static RawMeta MetaFrom(string path, PingResult ping)
    {
        var meta = new RawMeta
        {
            Make = Prop(ping, "dng:make"),
            Model = Prop(ping, "dng:camera.model.name"),
            Software = Prop(ping, "dng:software"),
            LensModel = Prop(ping, "dng:lens") is { } lens && !lens.Contains("e+") ? lens : null,
        };
        if (Prop(ping, "dng:create.date") is { } created
            && DateTimeOffset.TryParse(created, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto))
        {
            // LibRaw keeps the camera clock as local time; ImageMagick prints it with a UTC suffix.
            var local = new DateTime(dto.Year, dto.Month, dto.Day, dto.Hour, dto.Minute, dto.Second, DateTimeKind.Unspecified);
            meta.Timestamp = new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local)).ToUniversalTime();
        }

        var header = ExifReader.ReadPrefix(path, 512 * 1024) ?? [];
        float? shutter = null, aperture = null, focal = null, iso = null;
        foreach (var exif in AllTiffBlocks(header))
        {
            float? Rat(ushort num) => exif.Fields.FirstOrDefault(f => f.Tag.Number == num && f.Value.Type is 5 or 10) is { } fld
                ? fld.Value.Type == 5 ? (float)fld.Value.Rationals![0].ToF64() : (float)fld.Value.SRationals![0].ToF64()
                : null;
            shutter ??= Rat(0x829a);
            aperture ??= Rat(0x829d);
            focal ??= Rat(0x920a);
            iso ??= exif.Fields.FirstOrDefault(f => f.Tag.Number == 0x8827)?.Value.GetUInt(0) is { } i ? i : null;
            meta.Artist ??= AsciiByNumber(exif, 0x13b);
            meta.Description ??= AsciiByNumber(exif, 0x10e);
            meta.LensMake ??= AsciiByNumber(exif, 0xa433);
            meta.LensModel ??= AsciiByNumber(exif, 0xa434);
            meta.Make ??= AsciiByNumber(exif, 0x10f);
            meta.Model ??= AsciiByNumber(exif, 0x110);
            if (meta.FlashUsed is null && exif.Fields.FirstOrDefault(f => f.Tag.Number == 0x9209)?.Value.GetUInt(0) is { } flash)
                meta.FlashUsed = (flash & 1) == 1 ? "Fired" : "Not fired";
        }
        shutter ??= ParseShutterProp(Prop(ping, "dng:exposure.time"));
        aperture ??= PropFloat(ping, "dng:f.number");
        focal ??= PropFloat(ping, "dng:focal.length");
        iso ??= PropFloat(ping, "dng:iso.setting");

        if (iso is > 0) meta.IsoSpeed = ExifData.RustFloat(iso.Value);
        if (shutter is > 0) meta.Shutter = shutter >= 1f ? $"{ExifData.RustFloat(shutter.Value)} s" : $"1/{ExifData.RustFloat(1f / shutter.Value)} s";
        if (aperture is > 0) meta.Aperture = $"f/{ExifData.RustFloat(aperture.Value)}";
        if (focal is > 0) meta.FocalLen = $"{ExifData.RustFloat(focal.Value)} mm";
        return meta;
    }

    static float? ParseShutterProp(string? s)
    {
        if (s is null) return null;
        var parts = s.Split('/');
        static float? P(string v) => float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : null;
        if (parts.Length == 2 && P(parts[0]) is { } n && P(parts[1]) is { } d && d != 0) return n / d;
        return P(s);
    }

    static string? AsciiByNumber(ExifData exif, ushort number)
    {
        var field = exif.Fields.FirstOrDefault(f => f.Tag.Number == number && f.Value.Type == 2);
        return field is null ? null : ExifReader.GetField(exif, field.Tag);
    }

    static IEnumerable<ExifData> AllTiffBlocks(byte[] data)
    {
        int from = 0;
        int found = 0;
        while (from < data.Length && found < 6)
        {
            int ii = data.AsSpan(from).IndexOf("II\x2a\0"u8);
            int mm = data.AsSpan(from).IndexOf("MM\0\x2a"u8);
            int rel = ii < 0 ? mm : mm < 0 ? ii : Math.Min(ii, mm);
            if (rel < 0) yield break;
            int pos = from + rel;
            ExifData? exif = null;
            try { exif = ExifData.ReadRaw(data.AsSpan(pos).ToArray()); } catch { }
            if (exif is not null && exif.Fields.Count > 0)
            {
                found++;
                yield return exif;
            }
            from = pos + 4;
        }
    }

    static bool IsSameSizeEmbeddedJpeg(uint thumbW, uint thumbH, long rawW, long rawH)
    {
        long dw = Math.Abs(thumbW - rawW), dh = Math.Abs(thumbH - rawH);
        return dw * 100 <= Math.Max(rawW, 1) && dh * 100 <= Math.Max(rawH, 1);
    }

    static int? JpegExifOrientation(byte[] data)
    {
        var exif = ExifData.ReadFromContainer(data);
        return exif?.GetField(ExifTag.Orientation)?.Value.GetUInt(0) is { } o and >= 1 and <= 8 ? (int)o : null;
    }

    /// <summary>The embedded preview oriented and re-encoded, when it is full size.</summary>
    static byte[]? GetEmbeddedRawPreviewImage(string path)
    {
        var ping = Ping(path);
        if (ping.Thumbnail is not { Length: > 2 } thumb || thumb[0] != 0xFF || thumb[1] != 0xD8) return null;
        int orientation = RawOrientation(path);
        long rawW = ping.Width, rawH = ping.Height;
        if (orientation is 5 or 6 or 7 or 8) (rawW, rawH) = (rawH, rawW);
        var info = new MagickImageInfo(thumb);
        // Compare against both orientations: previews may be stored rotated or not.
        if (!IsSameSizeEmbeddedJpeg(info.Width, info.Height, rawW, rawH) && !IsSameSizeEmbeddedJpeg(info.Width, info.Height, rawH, rawW))
            return null;
        int orient = JpegExifOrientation(thumb) ?? RawFlipToExifOrientation(OrientationToFlip(orientation)) ?? 1;
        using var img = new MagickImage(thumb);
        ImageUtil.ApplyOrientation(img, orient);
        return ImageUtil.EncodeJpeg(img, 85);
    }

    static MagickImage RenderRaw(string path, bool fast)
    {
        var settings = new MagickReadSettings();
        settings.SetDefine(MagickFormat.Dng, "use-camera-wb", "true");
        if (fast) settings.SetDefine(MagickFormat.Dng, "interpolation-quality", "0");
        return new MagickImage(path, settings);
    }

    static byte[] RenderProcessedPreview(string path, uint maxEdge)
    {
        using var img = RenderRaw(path, fast: false);
        if (maxEdge > 0 && (img.Width > maxEdge || img.Height > maxEdge))
        {
            img.FilterType = FilterType.Lanczos;
            img.Resize(new MagickGeometry(maxEdge, maxEdge));
        }
        return ImageUtil.EncodeJpeg(img, 85);
    }

    public static byte[]? GetRawPreviewImage(string path, bool preferEmbedded)
    {
        if (preferEmbedded && GetEmbeddedRawPreviewImage(path) is { } embedded) return embedded;
        try { return RenderProcessedPreview(path, 4096); }
        catch { }
        return preferEmbedded ? null : GetEmbeddedRawPreviewImage(path);
    }

    static byte[]? GetProcessedRawThumbnail(string path, int thumbnailSize)
    {
        try
        {
            using var img = RenderRaw(path, fast: true);
            // image.thumbnail(u32::MAX, size): fit the height, keep aspect.
            uint h = (uint)Math.Max(thumbnailSize, 1);
            if (img.Height > h)
            {
                img.FilterType = FilterType.Triangle;
                img.Resize(new MagickGeometry(0, h));
            }
            return ImageUtil.EncodeJpeg(img, 85);
        }
        catch (Exception e)
        {
            Log.Error($"LibRaw render failed for {path}: {e.Message}");
            return null;
        }
    }

    static byte[]? GetEmbeddedJpegThumbnail(string path, int thumbnailSize)
    {
        var ping = Ping(path);
        if (ping.Thumbnail is not { Length: > 2 } thumb || thumb[0] != 0xFF || thumb[1] != 0xD8) return null;
        int orient = JpegExifOrientation(thumb) ?? RawFlipToExifOrientation(OrientationToFlip(RawOrientation(path))) ?? 1;
        var settings = new MagickReadSettings();
        settings.SetDefine(MagickFormat.Jpeg, "size", $"{thumbnailSize}x{thumbnailSize}");
        using var img = new MagickImage(thumb, settings);
        ImageUtil.ApplyOrientation(img, orient);
        uint h = (uint)Math.Max(thumbnailSize, 1);
        if (img.Height > h)
        {
            img.FilterType = FilterType.Triangle;
            img.Resize(new MagickGeometry(0, h));
        }
        return ImageUtil.EncodeJpeg(img, 85);
    }

    public static byte[]? GetRawThumbnail(string path, int thumbnailSize, bool preferEmbedded)
    {
        if (preferEmbedded && GetEmbeddedJpegThumbnail(path, thumbnailSize) is { } embedded) return embedded;
        if (GetProcessedRawThumbnail(path, thumbnailSize) is { } rendered) return rendered;
        return preferEmbedded ? null : GetEmbeddedJpegThumbnail(path, thumbnailSize);
    }
}

/// <summary>HEIF helpers (t_heif); libheif applies the HEIF transformations while decoding.</summary>
public static class Heif
{
    public static (long Width, long Height) GetDimensions(string path)
    {
        var info = new MagickImageInfo(path);
        if (info.Width == 0 || info.Height == 0) throw new PhotoLibraryException("libheif returned empty dimensions");
        return (info.Width, info.Height);
    }

    public static byte[]? GetThumbnail(string path, int orientation, int thumbnailSize)
    {
        try
        {
            using var img = new MagickImage(path);
            return ImageUtil.ResizeToJpeg(img, 1, (uint)thumbnailSize);
        }
        catch
        {
            // Some iPhone HEVC variants fail to decode; macOS can fall back to the system decoder.
            return OperatingSystem.IsMacOS() ? Platform.ThumbnailWithSips(path, thumbnailSize) : null;
        }
    }
}
