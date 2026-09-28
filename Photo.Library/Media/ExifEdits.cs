using ImageMagick;

namespace Photo.Library.Media;

/// <summary>Explicit, immutable metadata changes to apply when exporting a photograph.</summary>
public readonly record struct ExifEdit(string? Artist = null, string? Copyright = null, bool RemoveLocation = false);

/// <summary>EXIF output adapter. It keeps file mutation separate from photography calculations.</summary>
public static class ExifEdits
{
    public static void Apply(string sourcePath, string destinationPath, ExifEdit edit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        using var image = new MagickImage(sourcePath);
        var profile = image.GetExifProfile() ?? new ExifProfile();
        if (edit.Artist is not null) profile.SetValue(ImageMagick.ExifTag.Artist, edit.Artist);
        if (edit.Copyright is not null) profile.SetValue(ImageMagick.ExifTag.Copyright, edit.Copyright);
        if (edit.RemoveLocation)
        {
            profile.RemoveValue(ImageMagick.ExifTag.GPSLatitude);
            profile.RemoveValue(ImageMagick.ExifTag.GPSLongitude);
            profile.RemoveValue(ImageMagick.ExifTag.GPSLatitudeRef);
            profile.RemoveValue(ImageMagick.ExifTag.GPSLongitudeRef);
        }

        image.SetProfile(profile);
        image.Write(destinationPath);
    }
}
