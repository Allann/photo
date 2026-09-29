using System.Globalization;
using System.Text.RegularExpressions;
using ImageMagick;
using MagickExifTag = ImageMagick.ExifTag;
using MagickRational = ImageMagick.Rational;

namespace Photo.Library.Media;

/// <summary>The capture settings a Share carries across to Community, as the catalog recorded them.</summary>
public sealed record ShareCapture(
    string? Make, string? Model, string? ExposureTime, string? FNumber, string? FocalLength, string? IsoSpeed,
    DateTimeOffset? TakenAt)
{
    public static ShareCapture From(AFile file) =>
        new(file.EMake, file.EModel, file.EExposureTime, file.EFNumber, file.EFocalLength, file.EIsoSpeed, file.TakenDate);
}

/// <summary>
/// Renders the JPG that crosses to Community for a Share (ADR-0009): from any local source Desktop can decode
/// (JPG, RAW, HEIC, an edited copy), oriented, at most <see cref="MaxLongEdge"/> px on the long edge and
/// <see cref="MaxBytes"/> in size. All source metadata is dropped — GPS and serial numbers included — and only
/// the capture settings Community shows are written back. The local file is only read.
/// </summary>
public static partial class ShareRender
{
    public const uint MaxLongEdge = 2400;
    public const int MaxBytes = 25 * 1024 * 1024;

    public static async Task<byte[]> RenderAsync(string path, ShareCapture capture)
    {
        // The same decode the viewer uses, so RAW and HEIC come out as they look in Desktop.
        var source = await ImageUtil.GetFileImageBytesCached(path, preferEmbeddedRawPreview: false);
        return Render(source, capture);
    }

    public static byte[] Render(byte[] source, ShareCapture capture)
    {
        using var img = new MagickImage(source);
        img.AutoOrient();
        if (Math.Max(img.Width, img.Height) > MaxLongEdge)
        {
            img.FilterType = FilterType.Lanczos;
            img.Resize(new MagickGeometry(MaxLongEdge, MaxLongEdge));
        }

        var exif = Exif(capture);
        foreach (var quality in new[] { 90, 80, 70 })
        {
            using var attempt = (MagickImage)img.Clone();
            var jpg = ImageUtil.EncodeJpeg(attempt, quality, exif);
            if (jpg.Length <= MaxBytes) return jpg;
        }
        throw new PhotoLibraryException("The rendered JPG is larger than Community accepts.");
    }

    static ExifProfile Exif(ShareCapture c)
    {
        var p = new ExifProfile();
        if (!string.IsNullOrWhiteSpace(c.Make)) p.SetValue(MagickExifTag.Make, c.Make.Trim());
        if (!string.IsNullOrWhiteSpace(c.Model)) p.SetValue(MagickExifTag.Model, c.Model.Trim());
        if (Exposure(c.ExposureTime) is { } shutter) p.SetValue(MagickExifTag.ExposureTime, shutter);
        if (Number(c.FNumber) is { } fn) p.SetValue(MagickExifTag.FNumber, new MagickRational(fn, false));
        if (Number(c.FocalLength) is { } fl) p.SetValue(MagickExifTag.FocalLength, new MagickRational(fl, false));
        if (Number(c.IsoSpeed) is { } iso && iso is > 0 and <= ushort.MaxValue) p.SetValue(MagickExifTag.ISOSpeedRatings, [(ushort)iso]);
        if (c.TakenAt is { } taken)
            p.SetValue(MagickExifTag.DateTimeOriginal, taken.ToString("yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture));
        return p;
    }

    /// <summary>"1/250 s" or "2.5 s", as ExifDescribe writes them.</summary>
    internal static MagickRational? Exposure(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var m = FractionPattern().Match(text);
        if (m.Success && uint.TryParse(m.Groups[1].Value, out var num) && uint.TryParse(m.Groups[2].Value, out var den) && den > 0)
            return new MagickRational(num, den);
        return Number(text) is { } seconds && seconds > 0 ? new MagickRational(seconds, false) : null;
    }

    /// <summary>The first number in "f/2.8", "24 mm" or "ISO 400".</summary>
    internal static double? Number(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var m = NumberPattern().Match(text);
        return m.Success && double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    [GeneratedRegex(@"(\d+)\s*/\s*(\d+)")]
    private static partial Regex FractionPattern();

    [GeneratedRegex(@"\d+(\.\d+)?")]
    private static partial Regex NumberPattern();
}
