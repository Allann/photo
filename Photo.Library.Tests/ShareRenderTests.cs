using Photo.Library.Media;
using ImageMagick;
using MagickExifTag = ImageMagick.ExifTag;
using MagickRational = ImageMagick.Rational;

namespace Photo.Library.Tests;

public sealed class ShareRenderTests
{
    static readonly ShareCapture Capture = new("Canon", "EOS R5", "1/250 s", "f/5.6", "400 mm", "800",
        new DateTimeOffset(2026, 5, 1, 6, 30, 0, TimeSpan.Zero));

    /// <summary>A 4000x3000 JPEG stored sideways (orientation 6) with GPS and a serial number.</summary>
    static byte[] Source()
    {
        using var img = new MagickImage(MagickColors.SteelBlue, 4000, 3000);
        var exif = new ExifProfile();
        exif.SetValue(MagickExifTag.Orientation, (ushort)6);
        exif.SetValue(MagickExifTag.GPSLatitude, [new MagickRational(27, 1), new MagickRational(30, 1), new MagickRational(0, 1)]);
        exif.SetValue(MagickExifTag.GPSLatitudeRef, "S");
        exif.SetValue(MagickExifTag.SerialNumber, "SN-123456");
        img.SetProfile(exif);
        img.Orientation = OrientationType.RightTop;
        img.Format = MagickFormat.Jpeg;
        return img.ToByteArray();
    }

    [Fact]
    public void Render_fits_the_long_edge_and_applies_orientation()
    {
        using var jpg = new MagickImage(ShareRender.Render(Source(), Capture));

        Assert.Equal(MagickFormat.Jpeg, jpg.Format);
        // Stored 4000x3000 but rotated 90°: portrait once oriented, long edge capped.
        Assert.Equal(ShareRender.MaxLongEdge, jpg.Height);
        Assert.Equal(1800u, jpg.Width);
    }

    [Fact]
    public void Render_drops_gps_and_serial_but_keeps_capture_settings()
    {
        using var jpg = new MagickImage(ShareRender.Render(Source(), Capture));
        var exif = jpg.GetExifProfile();

        Assert.NotNull(exif);
        Assert.Null(exif.GetValue(MagickExifTag.GPSLatitude));
        Assert.Null(exif.GetValue(MagickExifTag.SerialNumber));
        Assert.Equal("Canon", exif.GetValue(MagickExifTag.Make)?.Value);
        Assert.Equal("EOS R5", exif.GetValue(MagickExifTag.Model)?.Value);
        Assert.Equal(new MagickRational(1, 250), exif.GetValue(MagickExifTag.ExposureTime)?.Value);
        Assert.Equal(5.6, exif.GetValue(MagickExifTag.FNumber)!.Value.ToDouble(), 2);
        Assert.Equal(400, exif.GetValue(MagickExifTag.FocalLength)!.Value.ToDouble(), 2);
        Assert.Equal([(ushort)800], exif.GetValue(MagickExifTag.ISOSpeedRatings)!.Value);
        Assert.Equal("2026:05:01 06:30:00", exif.GetValue(MagickExifTag.DateTimeOriginal)?.Value);
    }

    [Fact]
    public void Render_never_upscales_a_small_image()
    {
        using var small = new MagickImage(MagickColors.Red, 800, 600) { Format = MagickFormat.Jpeg };

        using var jpg = new MagickImage(ShareRender.Render(small.ToByteArray(), Capture with { Make = null }));

        Assert.Equal(800u, jpg.Width);
        Assert.Null(jpg.GetExifProfile()?.GetValue(MagickExifTag.Make));
    }

    [Theory]
    [InlineData("1/250 s", 1u, 250u)]
    [InlineData("2 s", 2u, 1u)]
    public void Exposure_parses_the_catalog_format(string text, uint num, uint den) =>
        Assert.Equal(new MagickRational(num, den), ShareRender.Exposure(text));
}
