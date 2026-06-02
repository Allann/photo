using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using photo.Domain.Features.Identity;
using photo.Domain.Features.ImageIngest;
using photo.Infrastructure.Features.ImageIngest;
using Xunit;

namespace photo.Tests.Features.ImageIngest;

public class ImageIngestServiceTests
{
    private static readonly MemberId OwnerId = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));

    private static Stream CreateJpegStream(int width = 100, int height = 100)
    {
        using var image = new Image<Rgba32>(width, height);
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

    private static Stream CreateOversizedStream()
    {
        return new MemoryStream(new byte[26 * 1024 * 1024]);
    }

    private static ImageIngestService CreateService(out InMemoryBlobStorageService blobStorage)
    {
        blobStorage = new InMemoryBlobStorageService();
        return new ImageIngestService(blobStorage);
    }

    // ── Rejection cases ────────────────────────────────────────────────────────

    [Fact]
    public async Task IngestAsync_NonJpeg_ThrowsImageValidationException()
    {
        var service = CreateService(out _);
        using var stream = CreatePngStream();

        await Assert.ThrowsAsync<ImageValidationException>(
            () => service.IngestAsync(stream, OwnerId));
    }

    [Fact]
    public async Task IngestAsync_OversizedFile_ThrowsImageValidationException()
    {
        var service = CreateService(out _);
        using var stream = CreateOversizedStream();

        await Assert.ThrowsAsync<ImageValidationException>(
            () => service.IngestAsync(stream, OwnerId));
    }

    // ── Happy path ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task IngestAsync_ValidJpeg_WritesTwoBlobsToStorage()
    {
        var service = CreateService(out var blobStorage);
        using var stream = CreateJpegStream(3000, 2000);

        await service.IngestAsync(stream, OwnerId);

        Assert.Equal(2, blobStorage.Uploads.Count);
    }

    [Fact]
    public async Task IngestAsync_ValidJpeg_MasterBlobNameMatchesPattern()
    {
        var service = CreateService(out var blobStorage);
        using var stream = CreateJpegStream();

        var result = await service.IngestAsync(stream, OwnerId);

        Assert.Matches(
            $@"^{OwnerId.Id}/[0-9a-f\-]{{36}}-master\.jpg$",
            result.MasterId.Value);
    }

    [Fact]
    public async Task IngestAsync_ValidJpeg_ThumbnailBlobNameMatchesPattern()
    {
        var service = CreateService(out var blobStorage);
        using var stream = CreateJpegStream();

        var result = await service.IngestAsync(stream, OwnerId);

        Assert.Matches(
            $@"^{OwnerId.Id}/[0-9a-f\-]{{36}}-thumb\.jpg$",
            result.ThumbnailId.Value);
    }

    [Fact]
    public async Task IngestAsync_ValidJpeg_MasterAndThumbnailShareSameImageId()
    {
        var service = CreateService(out _);
        using var stream = CreateJpegStream();

        var result = await service.IngestAsync(stream, OwnerId);

        var masterId = result.MasterId.Value.Split('/')[1].Replace("-master.jpg", "");
        var thumbId = result.ThumbnailId.Value.Split('/')[1].Replace("-thumb.jpg", "");
        Assert.Equal(masterId, thumbId);
    }

    [Fact]
    public async Task IngestAsync_LargeJpeg_MasterLongestEdgeAtMost2400px()
    {
        var service = CreateService(out var blobStorage);
        using var stream = CreateJpegStream(4000, 3000);

        await service.IngestAsync(stream, OwnerId);

        var masterBytes = blobStorage.Uploads.First(u => u.Id.Value.EndsWith("-master.jpg")).Content;
        using var masterImage = Image.Load<Rgba32>(new MemoryStream(masterBytes));
        Assert.True(Math.Max(masterImage.Width, masterImage.Height) <= 2400);
    }

    [Fact]
    public async Task IngestAsync_LargeJpeg_ThumbnailLongestEdgeAtMost800px()
    {
        var service = CreateService(out var blobStorage);
        using var stream = CreateJpegStream(4000, 3000);

        await service.IngestAsync(stream, OwnerId);

        var thumbBytes = blobStorage.Uploads.First(u => u.Id.Value.EndsWith("-thumb.jpg")).Content;
        using var thumbImage = Image.Load<Rgba32>(new MemoryStream(thumbBytes));
        Assert.True(Math.Max(thumbImage.Width, thumbImage.Height) <= 800);
    }

    [Fact]
    public async Task IngestAsync_ValidJpegWithGpsTags_PersistedBlobHasNoGpsTags()
    {
        var service = CreateService(out var blobStorage);

        // Create a JPEG with GPS tags
        using var jpegWithGps = new MemoryStream();
        {
            using var img = new Image<Rgba32>(200, 200);
            var profile = new SixLabors.ImageSharp.Metadata.Profiles.Exif.ExifProfile();
            profile.SetValue(SixLabors.ImageSharp.Metadata.Profiles.Exif.ExifTag.GPSLatitude,
                [new SixLabors.ImageSharp.Rational(48),
                 new SixLabors.ImageSharp.Rational(0),
                 new SixLabors.ImageSharp.Rational(0)]);
            profile.SetValue(SixLabors.ImageSharp.Metadata.Profiles.Exif.ExifTag.GPSLatitudeRef, "N");
            img.Metadata.ExifProfile = profile;
            img.Save(jpegWithGps, new SixLabors.ImageSharp.Formats.Jpeg.JpegEncoder());
            jpegWithGps.Position = 0;
        }

        var result = await service.IngestAsync(jpegWithGps, OwnerId);

        // Decode the persisted master blob bytes and check no GPS tags remain
        var masterBytes = blobStorage.Uploads.First(u => u.Id.Value.EndsWith("-master.jpg")).Content;
        using var masterImage = Image.Load<Rgba32>(new MemoryStream(masterBytes));
        var profile2 = masterImage.Metadata.ExifProfile;
        Assert.True(profile2 is null ||
            !profile2.Values.Any(v => v.Tag.ToString().StartsWith("GPS", StringComparison.Ordinal)));
    }
}
