using photo.Domain.Features.Shared;
using photo.Infrastructure.Features.ImageIngest;

namespace photo.Tests.Features.ImageIngest;

internal sealed class InMemoryBlobStorageService : IBlobStorageService
{
    public List<(BlobId Id, byte[] Content, string ContentType)> Uploads { get; } = [];

    public Task<BlobId> UploadAsync(Stream content, string blobName, string contentType, CancellationToken ct = default)
    {
        using var ms = new MemoryStream();
        content.CopyTo(ms);
        var id = new BlobId(blobName);
        Uploads.Add((id, ms.ToArray(), contentType));
        return Task.FromResult(id);
    }
}
