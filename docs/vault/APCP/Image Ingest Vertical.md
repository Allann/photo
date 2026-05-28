# Image Ingest Vertical

**Context document**: `photo.Api/Features/ImageIngest/CONTEXT.md`
**Feature slice**: `photo.Api/Features/ImageIngest/`
**Infrastructure**: Azure Container Apps (persistent — required for watermark pipeline; serverless rejected)

The processing pipeline that runs on every photo upload. Produces a Master and a Thumbnail, stores both, and discards the original. No original is ever stored.

## Pipeline steps (in order)

1. Validate format — JPG only, 25 MB max. Reject RAW and PNG at the boundary.
2. Strip GPS coordinates and device serial number EXIF fields.
3. Resize to **Master**: 2400 px longest edge, JPG 85% quality.
4. Resize to **Thumbnail**: 800 px longest edge, JPG 70% quality.
5. Write Master and Thumbnail to Azure Blob Storage.
6. Discard the original upload.

## Module interface (from PRD)

```csharp
IngestAsync(Stream upload, Guid ownerId) → (Guid masterId, Guid thumbnailId)
```

Blob references returned to [[Posts Vertical]] for storage on `post.master_blob_id` and `post.thumbnail_blob_id`.

## Key invariants

- Original is **always** discarded — never stored, never retrievable
- GPS and device serial EXIF fields are stripped **before** any storage write
- Resizing targets are fixed — not configurable per upload

## Infrastructure note

Runs on Azure Container Apps (persistent process), not Azure Functions. The watermarking pipeline in [[Image Serving Vertical]] has the same constraint. Serverless cold-start latency is incompatible with synchronous image processing.

## Test priorities (highest-value in the codebase)

These are pure deterministic transformations — highest ROI for testing:

- Format rejection: non-JPG and oversized files return an error; no partial output written
- EXIF stripping: assert GPS and device serial fields are absent from both Master and Thumbnail
- Correct output dimensions: Master ≤ 2400 px longest edge; Thumbnail ≤ 800 px longest edge
- Original discarded: assert no blob with the upload's original content exists after ingest

## Related

[[Verticals Index]] | [[Posts Vertical]] | [[Image Serving Vertical]]
