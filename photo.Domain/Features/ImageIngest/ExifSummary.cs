namespace photo.Domain.Features.ImageIngest;

/// <summary>
/// The EXIF shown with a Version. GPS and device serial numbers are stripped at ingest and never appear here.
/// </summary>
public sealed record ExifSummary(
    string? ShutterSpeed,
    string? Aperture,
    int? Iso,
    string? FocalLength,
    string? Make,
    string? Model,
    DateTime? DateShot)
{
    public static readonly ExifSummary Empty = new(null, null, null, null, null, null, null);
}
