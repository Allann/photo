using photo.Domain.Features.Identity;

namespace photo.Domain.Features.ImageIngest;

public interface IImageIngestService
{
    Task<IngestResult> IngestAsync(Stream upload, MemberId owner, CancellationToken ct = default);
}
