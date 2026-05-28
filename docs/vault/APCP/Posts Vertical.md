# Posts Vertical

**Context document**: `photo.Api/Features/Posts/CONTEXT.md`
**Feature slice**: `photo.Api/Features/Posts/`
**Database tables**: `post`, `appreciation`

Manages the creation, metadata, visibility flags, and moderation of individual photo posts. A Post is the atomic unit of content — it belongs to one Group and one Member.

## Upload constraints

- JPG only, 25 MB max — RAW and PNG rejected at the boundary (not silently dropped)
- Upload triggers [[Image Ingest Vertical]] pipeline immediately
- Original is discarded after ingest; only Master and Thumbnail are stored

## EXIF handling

Auto-extracted and stored on `post`:

| Field | Stored |
|---|---|
| Shutter speed, aperture, ISO | ✓ |
| Focal length, camera make/model | ✓ |
| Date shot | ✓ |
| GPS coordinates | ✗ stripped at ingest |
| Device serial number | ✗ stripped at ingest |

GPS and serial are stripped at ingest and **never stored** — this is a privacy invariant, not a UI preference.

## Moderation flags (set by post owner at upload)

- **Owner Approval** (`post.owner_approved`): permits image in public-facing views. Without it, image visible to logged-in Members only.
- **Critique Request** (`post.critique_requested`): permits structured Critique. Without it, Members can only give Appreciation.

## Appreciation

Simple like count. Any Member can appreciate any Post. Stored as unique `(member_id, post_id)` pairs — no duplicates. Lives in this module, not Critique.

## Member Gallery aggregation

`Member Gallery` aggregates Posts by querying `post.owner_id` across all Groups — no separate copy of Post data.

## Key invariants

- A Post belongs to exactly one Group and one Member
- Full-resolution image is never served publicly — enforced by [[Image Serving Vertical]], not this module
- GPS and serial EXIF fields are stripped at ingest and never appear in `post`

## Test priorities

- Format rejection (non-JPG, oversized) at the upload boundary
- EXIF stripping: assert GPS and serial fields absent from stored output
- Owner Approval gate: unapproved Posts not visible to unauthenticated callers

## Related

[[Verticals Index]] | [[Groups Vertical]] | [[Image Ingest Vertical]] | [[Image Serving Vertical]] | [[Critique Vertical]] | [[Member Gallery Vertical]]
