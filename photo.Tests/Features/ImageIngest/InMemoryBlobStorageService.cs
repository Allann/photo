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
        lock (Uploads) Uploads.Add((id, ms.ToArray(), contentType));
        return Task.FromResult(id);
    }

    public Task<Stream?> OpenReadAsync(BlobId id, CancellationToken ct = default)
    {
        (BlobId Id, byte[] Content, string ContentType) match;
        lock (Uploads) match = Uploads.FirstOrDefault(u => u.Id == id);
        return Task.FromResult<Stream?>(match.Id is null ? null : new MemoryStream(match.Content));
    }

    public List<BlobId> Deleted { get; } = [];

    public Task DeleteAsync(BlobId id, CancellationToken ct = default)
    {
        lock (Uploads)
        {
            Uploads.RemoveAll(u => u.Id == id);
            Deleted.Add(id);
        }
        return Task.CompletedTask;
    }
}
