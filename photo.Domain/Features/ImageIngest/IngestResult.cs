using photo.Domain.Features.Shared;

namespace photo.Domain.Features.ImageIngest;

public sealed record IngestResult(BlobId MasterId, BlobId ThumbnailId, ExifSummary Exif);
