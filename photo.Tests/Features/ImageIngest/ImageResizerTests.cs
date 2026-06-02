using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.PixelFormats;
using photo.Infrastructure.Features.ImageIngest;
using Xunit;

namespace photo.Tests.Features.ImageIngest;

public class ImageResizerTests
{
    private static Image<Rgba32> CreateImage(int width, int height) =>
        new(width, height);

    private static Image<Rgba32> DecodeOutput(MemoryStream ms)
    {
        ms.Position = 0;
        return Image.Load<Rgba32>(ms);
    }

    [Fact]
    public void Resize_ImageLargerThanMax_LongestEdgeEqualsMax()
    {
        using var source = CreateImage(3000, 2000);
        using var output = new MemoryStream();

        ImageResizer.Resize(source, maxLongestEdge: 2400, quality: 85, output);

        using var result = DecodeOutput(output);
        Assert.True(Math.Max(result.Width, result.Height) <= 2400);
    }

    [Fact]
    public void Resize_ImageSmallerThanMax_DimensionsUnchanged()
    {
        using var source = CreateImage(800, 600);
        using var output = new MemoryStream();

        ImageResizer.Resize(source, maxLongestEdge: 2400, quality: 85, output);

        using var result = DecodeOutput(output);
        Assert.Equal(800, result.Width);
        Assert.Equal(600, result.Height);
    }

    [Fact]
    public void Resize_PortraitImage_LongestEdgeRespected()
    {
        using var source = CreateImage(1200, 3600);
        using var output = new MemoryStream();

        ImageResizer.Resize(source, maxLongestEdge: 800, quality: 70, output);

        using var result = DecodeOutput(output);
        Assert.True(result.Height <= 800);
        Assert.True(result.Width <= 800);
    }

    [Fact]
    public void Resize_OutputIsJpeg()
    {
        using var source = CreateImage(100, 100);
        using var output = new MemoryStream();

        ImageResizer.Resize(source, maxLongestEdge: 2400, quality: 85, output);

        output.Position = 0;
        var header = new byte[2];
        output.Read(header, 0, 2);
        Assert.Equal(0xFF, header[0]);
        Assert.Equal(0xD8, header[1]);
    }

    [Fact]
    public void Resize_DoesNotMutateSource()
    {
        using var source = CreateImage(3000, 2000);
        var originalWidth = source.Width;
        var originalHeight = source.Height;
        using var output = new MemoryStream();

        ImageResizer.Resize(source, maxLongestEdge: 2400, quality: 85, output);

        Assert.Equal(originalWidth, source.Width);
        Assert.Equal(originalHeight, source.Height);
    }
}
