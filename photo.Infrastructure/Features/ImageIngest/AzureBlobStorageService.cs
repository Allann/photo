using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using photo.Domain.Features.Shared;

namespace photo.Infrastructure.Features.ImageIngest;

internal sealed class AzureBlobStorageService(BlobServiceClient blobServiceClient) : IBlobStorageService
{
    private const string ContainerName = "photos";

    public async Task<BlobId> UploadAsync(Stream content, string blobName, string contentType, CancellationToken ct = default)
    {
        var container = blobServiceClient.GetBlobContainerClient(ContainerName);
        await container.CreateIfNotExistsAsync(cancellationToken: ct);

        var blob = container.GetBlobClient(blobName);
        await blob.UploadAsync(content, new BlobHttpHeaders { ContentType = contentType }, cancellationToken: ct);

        return new BlobId(blobName);
    }

    public async Task<Stream?> OpenReadAsync(BlobId id, CancellationToken ct = default)
    {
        var blob = blobServiceClient.GetBlobContainerClient(ContainerName).GetBlobClient(id.Value);
        try
        {
            return await blob.OpenReadAsync(cancellationToken: ct);
        }
        catch (Azure.RequestFailedException ex) when (ex.Status == 404)
        {
            return null;
        }
    }

    public async Task DeleteAsync(BlobId id, CancellationToken ct = default) =>
        await blobServiceClient.GetBlobContainerClient(ContainerName).GetBlobClient(id.Value)
            .DeleteIfExistsAsync(DeleteSnapshotsOption.IncludeSnapshots, cancellationToken: ct);
}
