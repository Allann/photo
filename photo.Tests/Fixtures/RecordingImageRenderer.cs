using photo.Infrastructure.Features.ImageServing;

namespace photo.Tests.Fixtures;

/// <summary>Delegates to the real renderer and remembers the watermark and tier of the latest render.</summary>
internal sealed class RecordingImageRenderer(IImageRenderer inner) : IImageRenderer
{
    public string? LastWatermark { get; private set; }
    public ImageTier? LastTier { get; private set; }

    public Task<byte[]> RenderAsync(Stream stored, ImageTier tier, string watermark, CancellationToken ct = default)
    {
        LastWatermark = watermark;
        LastTier = tier;
        return inner.RenderAsync(stored, tier, watermark, ct);
    }
}
