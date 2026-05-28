# Image Ingest

The processing pipeline that runs on every photo upload. Responsible for format validation, privacy-preserving EXIF stripping, resizing, and writing the derived images to blob storage. The original upload is always discarded — no original is ever stored.

## Language

**Image Ingest**:
The pipeline run on every upload. Validates format (JPG only, 25 MB max — RAW and PNG rejected), strips GPS and device serial EXIF fields, resizes to a Master and a Thumbnail, writes both to blob storage, then discards the original.
_Avoid_: Upload processing, image pipeline, image processing

**Master**:
The single stored version of an uploaded photo after ingest. 2400 px longest edge, JPG 85% quality. Never served directly — Image Serving applies the Visible Watermark and Image Quality Tier at serve time.
_Avoid_: Source image, processed image, full-size, original

**Thumbnail**:
A small stored version of an uploaded photo after ingest. 800 px longest edge, JPG 70% quality. Used in grid views, Group browse, and public views.
_Avoid_: Preview, small image, icon, low-res

**EXIF Stripping**:
The removal of GPS coordinates and device serial numbers from uploaded photos during Image Ingest. Performed before storage — these fields are never written to the database or blob storage. All other EXIF fields (shutter speed, aperture, ISO, focal length, camera make/model, date shot) are retained and displayed.
_Avoid_: Privacy filter, metadata removal, EXIF cleaning
