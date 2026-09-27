using photo.Domain.Features.Identity;
using photo.Domain.Features.ImageIngest;

namespace photo.Infrastructure.Features.ImageIngest;

internal sealed class ImageIngestService(IBlobStorageService blobStorage) : IImageIngestService
{
    private const int MaxFileSizeBytes = 25 * 1024 * 1024;
    private const int MasterLongestEdge = 2400;
    private const int MasterQuality = 85;
    private const int ThumbnailLongestEdge = 800;
    private const int ThumbnailQuality = 70;

    public async Task<IngestResult> IngestAsync(Stream upload, MemberId owner, CancellationToken ct = default)
    {
        // Buffer to MemoryStream — upload stream may not be seekable
        using var buffer = new MemoryStream();
        await upload.CopyToAsync(buffer, ct);
        buffer.Position = 0;

        if (buffer.Length > MaxFileSizeBytes)
            throw new ImageValidationException("File size must not exceed 25 MB.");

        ExifProcessor.ValidateJpeg(buffer);
        buffer.Position = 0;

        using var image = ExifProcessor.LoadAndStripPrivacyTags(buffer);

        // Guard against decompression bombs (max 50 MP for a 25 MB JPEG)
        const int MaxPixels = 50_000_000;
        if (image.Width * image.Height > MaxPixels)
            throw new ImageValidationException($"Image dimensions exceed the maximum allowed size ({MaxPixels / 1_000_000} MP).");

        var imageId = Guid.NewGuid();
        var masterName = $"{owner.Id}/{imageId}-master.jpg";
        var thumbName = $"{owner.Id}/{imageId}-thumb.jpg";

        using var masterStream = new MemoryStream();
        ImageResizer.Resize(image, MasterLongestEdge, MasterQuality, masterStream);
        masterStream.Position = 0;
        var masterId = await blobStorage.UploadAsync(masterStream, masterName, "image/jpeg", ct);

        using var thumbStream = new MemoryStream();
        ImageResizer.Resize(image, ThumbnailLongestEdge, ThumbnailQuality, thumbStream);
        thumbStream.Position = 0;
        var thumbId = await blobStorage.UploadAsync(thumbStream, thumbName, "image/jpeg", ct);

        return new IngestResult(masterId, thumbId, ExifProcessor.Summarise(image));
    }
}
