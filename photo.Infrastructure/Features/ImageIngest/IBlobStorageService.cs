using photo.Domain.Features.Shared;

namespace photo.Infrastructure.Features.ImageIngest;

public interface IBlobStorageService
{
    Task<BlobId> UploadAsync(Stream content, string blobName, string contentType, CancellationToken ct = default);

    /// <summary>Opens a stored blob for reading, or returns null if it does not exist.</summary>
    Task<Stream?> OpenReadAsync(BlobId id, CancellationToken ct = default);

    /// <summary>Deletes a stored blob; deleting one that does not exist is not an error.</summary>
    Task DeleteAsync(BlobId id, CancellationToken ct = default);
}
