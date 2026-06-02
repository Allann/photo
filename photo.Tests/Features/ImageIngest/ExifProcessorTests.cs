using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Metadata.Profiles.Exif;
using SixLabors.ImageSharp.PixelFormats;
using photo.Domain.Features.ImageIngest;
using photo.Infrastructure.Features.ImageIngest;
using Xunit;

namespace photo.Tests.Features.ImageIngest;

public class ExifProcessorTests
{
    // ── Helpers ────────────────────────────────────────────────────────────────

    private static Stream CreateJpegStream(Action<ExifProfile>? configureExif = null)
    {
        using var image = new Image<Rgba32>(100, 100);
        if (configureExif is not null)
        {
            var profile = new ExifProfile();
            configureExif(profile);
            image.Metadata.ExifProfile = profile;
        }
        var ms = new MemoryStream();
        image.Save(ms, new JpegEncoder());
        ms.Position = 0;
        return ms;
    }

    private static Stream CreatePngStream()
    {
        using var image = new Image<Rgba32>(10, 10);
        var ms = new MemoryStream();
        image.Save(ms, new PngEncoder());
        ms.Position = 0;
        return ms;
    }

    // ── ValidateJpeg ───────────────────────────────────────────────────────────

    [Fact]
    public void ValidateJpeg_ValidJpeg_DoesNotThrow()
    {
        using var stream = CreateJpegStream();
        ExifProcessor.ValidateJpeg(stream);
    }

    [Fact]
    public void ValidateJpeg_PngStream_ThrowsImageValidationException()
    {
        using var stream = CreatePngStream();
        Assert.Throws<ImageValidationException>(() => ExifProcessor.ValidateJpeg(stream));
    }

    [Fact]
    public void ValidateJpeg_ResetsStreamPosition()
    {
        using var stream = CreateJpegStream();
        ExifProcessor.ValidateJpeg(stream);
        Assert.Equal(0, stream.Position);
    }

    // ── LoadAndStripPrivacyTags ────────────────────────────────────────────────

    [Fact]
    public void LoadAndStripPrivacyTags_RemovesGpsTags()
    {
        using var stream = CreateJpegStream(p =>
        {
            p.SetValue(ExifTag.GPSLatitude, [new Rational(48), new Rational(51), new Rational(0)]);
            p.SetValue(ExifTag.GPSLatitudeRef, "N");
            p.SetValue(ExifTag.GPSLongitude, [new Rational(2), new Rational(21), new Rational(0)]);
            p.SetValue(ExifTag.GPSLongitudeRef, "E");
        });

        using var image = ExifProcessor.LoadAndStripPrivacyTags(stream);

        var profile = image.Metadata.ExifProfile;
        Assert.True(profile is null ||
            !profile.Values.Any(v => v.Tag.ToString().StartsWith("GPS", StringComparison.Ordinal)));
    }

    [Fact]
    public void LoadAndStripPrivacyTags_RemovesDeviceSerialTags()
    {
        using var stream = CreateJpegStream(p =>
        {
            p.SetValue(ExifTag.SerialNumber, "SN-ABC-123");
            p.SetValue(ExifTag.LensSerialNumber, "LN-XYZ-456");
            p.SetValue(ExifTag.OwnerName, "Owner Name");
        });

        using var image = ExifProcessor.LoadAndStripPrivacyTags(stream);

        var profile = image.Metadata.ExifProfile;
        Assert.True(profile is null || (
            !profile.Values.Any(v => v.Tag == ExifTag.SerialNumber) &&
            !profile.Values.Any(v => v.Tag == ExifTag.LensSerialNumber) &&
            !profile.Values.Any(v => v.Tag == ExifTag.OwnerName)));
    }

    [Fact]
    public void LoadAndStripPrivacyTags_RetainsNonPrivateTags()
    {
        using var stream = CreateJpegStream(p =>
        {
            p.SetValue(ExifTag.Make, "TestCamera");
            p.SetValue(ExifTag.Model, "TestModel");
            p.SetValue(ExifTag.GPSLatitude, [new Rational(48), new Rational(0), new Rational(0)]);
        });

        using var image = ExifProcessor.LoadAndStripPrivacyTags(stream);

        var profile = image.Metadata.ExifProfile;
        Assert.NotNull(profile);
        Assert.Contains(profile.Values, v => v.Tag == ExifTag.Make);
        Assert.Contains(profile.Values, v => v.Tag == ExifTag.Model);
    }

    [Fact]
    public void LoadAndStripPrivacyTags_NoExif_DoesNotThrow()
    {
        using var stream = CreateJpegStream();
        using var image = ExifProcessor.LoadAndStripPrivacyTags(stream);
        Assert.NotNull(image);
    }
}
