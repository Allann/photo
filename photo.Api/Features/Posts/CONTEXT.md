# Posts

Manages the creation, metadata, visibility flags, and moderation of individual photo posts. A Post is the atomic unit of content on the platform — it belongs to one Group and one Member. The Member Gallery aggregates Posts across Groups.

## Language

**Post**:
A single uploaded photo with associated metadata, Appreciation, and optional Critique. The atomic unit of content. Belongs to one Group and one Member.
_Avoid_: Image, upload, submission, photo

**Post Metadata**:
Data attached to a Post: auto-extracted EXIF (shutter speed, aperture, ISO, focal length, camera make/model, date shot) and optional user-supplied Shooting Context. GPS coordinates and device serial numbers are stripped at Image Ingest and never stored.
_Avoid_: Photo data, image info, EXIF (as a general UI label)

**Shooting Context**:
Optional free-text field on a Post where the owner describes conditions, intent, or equipment notes not captured by EXIF. Valid for all camera types including phones.
_Avoid_: Shooting notes, photo description, caption, context notes

**Owner Approval**:
A flag set by the post owner permitting the image to appear in public-facing views (thumbnails, Thematic Galleries, Group browse). Without Owner Approval, the image is visible to logged-in Members only.
_Avoid_: Public flag, sharing permission, visibility setting, public post

**Critique Request**:
A flag set by the post owner at upload time indicating structured Critique is welcome on this Post. Without this flag, Members can only give Appreciation.
_Avoid_: Feedback request, critique flag, open for critique
