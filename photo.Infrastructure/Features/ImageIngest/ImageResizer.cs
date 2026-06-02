using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace photo.Infrastructure.Features.ImageIngest;

internal static class ImageResizer
{
    public static void Resize(Image<Rgba32> source, int maxLongestEdge, int quality, Stream output)
    {
        var targetSize = CalculateSize(source.Width, source.Height, maxLongestEdge);

        using var resized = source.Clone(ctx =>
            ctx.AutoOrient().Resize(targetSize.Width, targetSize.Height));

        resized.Save(output, new JpegEncoder { Quality = quality });
    }

    private static Size CalculateSize(int width, int height, int maxLongestEdge)
    {
        var longest = Math.Max(width, height);
        if (longest <= maxLongestEdge)
            return new Size(width, height);

        var scale = (double)maxLongestEdge / longest;
        return new Size((int)Math.Round(width * scale), (int)Math.Round(height * scale));
    }
}
