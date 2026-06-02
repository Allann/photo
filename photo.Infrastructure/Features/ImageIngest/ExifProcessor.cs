using MetadataExtractor;
using MetadataExtractor.Formats.Jpeg;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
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
}
