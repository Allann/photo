# Image Ingest Pipeline — Design Spec

**Date:** 2026-06-02  
**Issue:** #6  
**Status:** Approved

## Overview

The Image Ingest pipeline validates, strips privacy EXIF data, resizes, and stores every uploaded photo. It is infrastructure-only — no Group or Post domain concepts are involved. The pipeline is consumed by the Post module (#12) via a domain service interface.

The original upload stream is never persisted. Two derived images are written to blob storage: a Master and a Thumbnail.

## Interface

```csharp
// photo.Domain/Features/ImageIngest/IImageIngestService.cs
Task<IngestResult> IngestAsync(Stream upload, MemberId owner, CancellationToken ct = default);

record IngestResult(BlobId MasterId, BlobId ThumbnailId);
```

Validation failures throw `ImageValidationException` (domain layer) with a descriptive message. The caller is responsible for mapping this to an HTTP response.

## Components

```
photo.Domain/Features/ImageIngest/
  IImageIngestService.cs
  IngestResult.cs
  ImageValidationException.cs

photo.Infrastructure/Features/ImageIngest/
  ImageIngestService.cs       — orchestrates the pipeline
  ExifProcessor.cs            — read (MetadataExtractor) + strip (ImageSharp)
  ImageResizer.cs             — resize + encode at target quality (ImageSharp)
  IBlobStorageService.cs      — storage abstraction
  AzureBlobStorageService.cs  — Azure.Storage.Blobs implementation

photo.Tests/Features/ImageIngest/
  ImageIngestServiceTests.cs
  ExifProcessorTests.cs
  Fixtures/                   — small real JPEG files used as test inputs
```

## Pipeline Steps

Executed in order by `ImageIngestService.IngestAsync`:

1. **Size check** — reject if stream length > 25 MB (`ImageValidationException`)
2. **Format check** — MetadataExtractor confirms JPEG SOI marker; reject PNG, RAW, WEBP (`ImageValidationException`)
3. **EXIF read** — MetadataExtractor extracts the retained tag inventory (shutter speed, aperture, ISO, focal length, camera make/model, date shot) for future use by Posts
4. **EXIF strip** — ImageSharp loads the image and removes privacy tags before any resize
5. **Resize → Master** — ImageResizer: 2400 px longest edge, JPG 85% quality
6. **Resize → Thumbnail** — ImageResizer: 800 px longest edge, JPG 70% quality
7. **Write blobs** — AzureBlobStorageService writes both; original stream is not written
8. **Return** — `IngestResult(MasterId, ThumbnailId)`

## EXIF Handling

### Tags removed (privacy)

| Category | Tags |
|---|---|
| GPS | All tags in the GPS IFD — `GPSLatitude`, `GPSLongitude`, `GPSAltitude`, their `Ref` variants, `GPSTimestamp`, `GPSDateStamp`, and all remaining GPS subtags. Removed by iterating `ExifProfile.Values` and stripping any tag whose name starts with `GPS`. |
| Device identity | `BodySerialNumber`, `LensSerialNumber`, `CameraOwnerName` |

### Tags retained

`ExposureTime`, `FNumber`, `ISOSpeedRatings`, `FocalLength`, `Make`, `Model`, `DateTimeOriginal`, and all other non-GPS, non-serial tags.

### Library responsibilities

- **MetadataExtractor** — read-only pass: format validation and tag inventory extraction. Never modifies image bytes.
- **ImageSharp** — write pass: loads image, removes privacy tags from `ExifProfile`, resizes, encodes. No intermediate disk or memory save between strip and resize.

## Blob Storage

**Container:** `photos`

**Blob naming:**
```
{memberId}/{imageId}-master.jpg
{memberId}/{imageId}-thumb.jpg
```

`imageId` is a new `Guid` generated at ingest time, shared by both blobs. `BlobId` stores the full path string (e.g. `3fa85f64-5717.../3fa85f64-5717...-master.jpg`).

**Connection string key:** `blobs` — injected automatically by Aspire in local dev (Azurite), set in Azure App Configuration for production. No environment-specific branching in code.

## Dev Infrastructure (Aspire AppHost)

```csharp
// additions to AppHost.cs
var storage = builder.AddAzureStorage("storage")
    .AddBlobs("blobs")
    .RunAsEmulator();           // Azurite in local dev

postgres.WithPgAdmin();         // pgAdmin for DB inspection

builder.AddProject<Projects.photo_Api>("api")
    ...
    .WithReference(storage);
```

## Testing

### `ExifProcessorTests`

Uses real JPEG fixtures in `photo.Tests/Fixtures/`:

| Scenario | Assertion |
|---|---|
| JPEG with GPS tags | All GPS tags absent after strip; retained tags (`Make`, `Model`, `ExposureTime`, etc.) present |
| JPEG without EXIF | No exception thrown; processing completes normally |
| PNG stream | `ImageValidationException` thrown before any image decode |

### `ImageIngestServiceTests`

Doubles `IBlobStorageService` with an in-memory fake:

| Scenario | Assertion |
|---|---|
| Non-JPEG stream | `ImageValidationException` |
| Stream > 25 MB | `ImageValidationException` |
| Valid JPEG | Master longest edge ≤ 2400 px; Thumbnail longest edge ≤ 800 px; both blobs written exactly once; original stream not written to storage |
| Valid JPEG | Both returned `BlobId` values match `{memberId}/{guid}-master.jpg` and `{memberId}/{guid}-thumb.jpg` patterns |

No integration tests against Azurite — the `IBlobStorageService` abstraction makes unit tests sufficient for pipeline logic. Azurite connectivity is verified by running the AppHost locally.

## Packages Required

| Package | Project | Purpose |
|---|---|---|
| `SixLabors.ImageSharp` | Infrastructure | Resize, EXIF strip, encode |
| `MetadataExtractor` | Infrastructure | Format validation, EXIF read |
| `Azure.Storage.Blobs` | Infrastructure | Blob writes |
| `Aspire.Azure.Storage.Blobs` | Api | Aspire-wired blob client |

## Out of Scope

- Group and Post domain concepts (consumed by #12)
- EXIF display on Posts (consumed by #12 — tag inventory is extracted here but not stored yet)
- Image Serving, watermarking, quality tiers (#11)
- C2PA / Content Credentials (post-launch per ADR-0005)
