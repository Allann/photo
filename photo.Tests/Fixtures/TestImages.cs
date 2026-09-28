using System.Net.Http.Headers;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Metadata.Profiles.Exif;
using SixLabors.ImageSharp.PixelFormats;

namespace photo.Tests.Fixtures;

internal static class TestImages
{
    /// <summary>A small JPEG carrying display EXIF plus GPS and serial tags that ingest must strip.</summary>
    public static byte[] JpegWithExif()
    {
        using var image = new Image<Rgba32>(64, 48);
        var profile = new ExifProfile();
        profile.SetValue(ExifTag.Make, "Canon");
        profile.SetValue(ExifTag.Model, "EOS R5");
        profile.SetValue(ExifTag.ExposureTime, new Rational(1, 250));
        profile.SetValue(ExifTag.FNumber, new Rational(56, 10));
        profile.SetValue(ExifTag.ISOSpeedRatings, [(ushort)400]);
        profile.SetValue(ExifTag.FocalLength, new Rational(400, 1));
        profile.SetValue(ExifTag.DateTimeOriginal, "2026:05:01 06:30:00");
        profile.SetValue(ExifTag.GPSLatitude, [new Rational(27, 1), new Rational(30, 1), new Rational(0, 1)]);
        profile.SetValue(ExifTag.GPSLatitudeRef, "S");
        profile.SetValue(ExifTag.SerialNumber, "SN-123456");
        image.Metadata.ExifProfile = profile;

        using var ms = new MemoryStream();
        image.Save(ms, new JpegEncoder());
        return ms.ToArray();
    }

    /// <summary>A plain JPEG larger than the medium tier, so serving has to scale it down.</summary>
    public static byte[] LargeJpeg(int width = 2400, int height = 1800)
    {
        using var image = new Image<Rgba32>(width, height, new Rgba32(40, 90, 140));
        using var ms = new MemoryStream();
        image.Save(ms, new JpegEncoder());
        return ms.ToArray();
    }

    public static byte[] Png()
    {
        using var image = new Image<Rgba32>(10, 10);
        using var ms = new MemoryStream();
        image.Save(ms, new PngEncoder());
        return ms.ToArray();
    }

    public static MultipartFormDataContent Form(byte[] photo, string fileName = "shot.jpg", string? shootingContext = null)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(photo);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(file, "photo", fileName);
        if (shootingContext is not null) form.Add(new StringContent(shootingContext), "shootingContext");
        return form;
    }

    public static MultipartFormDataContent VersionForm(byte[] photo, string? versionNote = null)
    {
        var form = Form(photo);
        if (versionNote is not null) form.Add(new StringContent(versionNote), "versionNote");
        return form;
    }
}
