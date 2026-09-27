using MetadataExtractor;
using MetadataExtractor.Formats.Jpeg;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using System.Globalization;
using SixLabors.ImageSharp.Metadata.Profiles.Exif;
using photo.Domain.Features.ImageIngest;

namespace photo.Infrastructure.Features.ImageIngest;

internal static class ExifProcessor
{
    private static readonly SixLabors.ImageSharp.Metadata.Profiles.Exif.ExifTag[] PrivateSerialTags =
    [
        SixLabors.ImageSharp.Metadata.Profiles.Exif.ExifTag.SerialNumber,
        SixLabors.ImageSharp.Metadata.Profiles.Exif.ExifTag.LensSerialNumber,
        SixLabors.ImageSharp.Metadata.Profiles.Exif.ExifTag.OwnerName,
    ];

    public static void ValidateJpeg(Stream stream)
    {
        IReadOnlyList<MetadataExtractor.Directory> directories;
        try
        {
            directories = ImageMetadataReader.ReadMetadata(stream);
        }
        catch (Exception ex)
        {
            throw new ImageValidationException($"Could not read image metadata: {ex.Message}");
        }
        finally
        {
            stream.Position = 0;
        }

        if (!directories.OfType<JpegDirectory>().Any())
            throw new ImageValidationException("Only JPEG images are accepted.");
    }

    public static Image<Rgba32> LoadAndStripPrivacyTags(Stream stream)
    {
        var image = Image.Load<Rgba32>(stream);
        var profile = image.Metadata.ExifProfile;
        if (profile is null)
            return image;

        var gpsTags = profile.Values
            .Where(v => v.Tag.ToString().StartsWith("GPS", StringComparison.Ordinal))
            .Select(v => v.Tag)
            .ToList();

        foreach (var tag in gpsTags)
            profile.RemoveValue(tag);

        foreach (var tag in PrivateSerialTags)
            profile.RemoveValue(tag);

        return image;
    }

    /// <summary>Reads the display EXIF. Call after <see cref="LoadAndStripPrivacyTags"/>.</summary>
    public static ExifSummary Summarise(Image image)
    {
        var profile = image.Metadata.ExifProfile;
        if (profile is null) return ExifSummary.Empty;

        string? shutter = null;
        if (profile.TryGetValue(ExifTag.ExposureTime, out var exposure) && exposure.Value.Denominator != 0)
        {
            var seconds = exposure.Value.ToDouble();
            shutter = seconds >= 1 || seconds <= 0
                ? seconds.ToString("0.#", CultureInfo.InvariantCulture)
                : $"1/{Math.Round(1 / seconds).ToString(CultureInfo.InvariantCulture)}";
        }

        string? aperture = null;
        if (profile.TryGetValue(ExifTag.FNumber, out var fNumber) && fNumber.Value.Denominator != 0)
            aperture = fNumber.Value.ToDouble().ToString("0.#", CultureInfo.InvariantCulture);

        int? iso = null;
        if (profile.TryGetValue(ExifTag.ISOSpeedRatings, out var isoValues) && isoValues.Value is { Length: > 0 } ratings)
            iso = ratings[0];

        string? focal = null;
        if (profile.TryGetValue(ExifTag.FocalLength, out var focalLength) && focalLength.Value.Denominator != 0)
            focal = focalLength.Value.ToDouble().ToString("0.#", CultureInfo.InvariantCulture);

        DateTime? dateShot = null;
        if (profile.TryGetValue(ExifTag.DateTimeOriginal, out var original)
            && DateTime.TryParseExact(original.Value, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed))
            dateShot = parsed;

        return new ExifSummary(
            shutter,
            aperture,
            iso,
            focal,
            profile.TryGetValue(ExifTag.Make, out var make) ? Clean(make.Value) : null,
            profile.TryGetValue(ExifTag.Model, out var model) ? Clean(model.Value) : null,
            dateShot);
    }

    private static string? Clean(string? value) =>
        value?.Trim('\0', ' ') is { Length: > 0 } cleaned ? cleaned : null;
}

