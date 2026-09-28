using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace photo.Infrastructure.Features.ImageServing;

/// <summary>The quality tier an image is served at (ADR-0003).</summary>
public sealed record ImageTier
{
    /// <summary>The stored Thumbnail as it is.</summary>
    public static readonly ImageTier Thumbnail = new("thumbnail", null);

    /// <summary>Derived from the Master at serve time, at most 1600 px on the long edge.</summary>
    public static readonly ImageTier Medium = new("medium", 1600);

    /// <summary>The Master at full resolution. Never served to guests.</summary>
    public static readonly ImageTier Full = new("full", null);

    public string Name { get; }

    /// <summary>The longest edge the served image may have; null keeps the stored size.</summary>
    public int? MaxLongEdge { get; }

    private ImageTier(string name, int? maxLongEdge) => (Name, MaxLongEdge) = (name, maxLongEdge);

    public override string ToString() => Name;
}

public interface IImageRenderer
{
    /// <summary>
    /// Renders a stored image at a tier with the visible watermark applied. The stored file is only read;
    /// the watermark exists solely in the returned bytes.
    /// </summary>
    Task<byte[]> RenderAsync(Stream stored, ImageTier tier, string watermark, CancellationToken ct = default);
}

public sealed class ImageRenderer : IImageRenderer
{
    public async Task<byte[]> RenderAsync(Stream stored, ImageTier tier, string watermark, CancellationToken ct = default)
    {
        using var image = await Image.LoadAsync<Rgba32>(stored, ct);

        if (tier.MaxLongEdge is { } edge && Math.Max(image.Width, image.Height) > edge)
            image.Mutate(x => x.Resize(new ResizeOptions { Mode = ResizeMode.Max, Size = new Size(edge, edge) }));

        ApplyWatermark(image, watermark);

        using var output = new MemoryStream();
        await image.SaveAsJpegAsync(output, new JpegEncoder { Quality = 85 }, ct);
        return output.ToArray();
    }

    /// <summary>Bottom-right text, scaled to the image, with a dark shadow so it reads on light and dark areas.</summary>
    private static void ApplyWatermark(Image<Rgba32> image, string text)
    {
        var scale = Math.Max(1, Math.Min(image.Width, image.Height) / 240);
        var margin = 2 * scale;

        // Shorten rather than overflow on very small images.
        while (text.Length > 1 && WatermarkFont.MeasureWidth(text, scale) + 2 * margin > image.Width)
            text = text[..^1];

        var x = image.Width - margin - WatermarkFont.MeasureWidth(text, scale);
        var y = image.Height - margin - WatermarkFont.GlyphHeight * scale;

        WatermarkFont.Draw(image, text, x + Math.Max(1, scale / 2), y + Math.Max(1, scale / 2), scale, new Rgba32(0, 0, 0, 150));
        WatermarkFont.Draw(image, text, x, y, scale, new Rgba32(255, 255, 255, 200));
    }
}
