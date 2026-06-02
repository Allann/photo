using photo.Domain.Features.Shared;

namespace photo.Infrastructure.Features.ImageIngest;

public interface IBlobStorageService
{
    Task<BlobId> UploadAsync(Stream content, string blobName, string contentType, CancellationToken ct = default);
}
