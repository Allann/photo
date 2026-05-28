# Member Gallery Vertical

**Context document**: `photo.Api/Features/MemberGallery/CONTEXT.md`
**Feature slice**: `photo.Api/Features/MemberGallery/`

Every Member gets a Member Gallery automatically on registration — no action required. It aggregates all their Posts across all Groups and serves as a replacement for a personal photography website.

## Access tiers

| Viewer | Quality | Posts shown |
|---|---|---|
| Guest (not logged in) | Thumbnail | Owner Approved only |
| Logged-in Member | Full resolution (Master) | All Posts by this Member |

Quality tier enforcement is handled by [[Image Serving Vertical]] — this module determines which Posts to include; serving determines what quality to deliver.

## URL scheme

System-generated in v1 (e.g. `platform.com/gallery/abc123`). Custom Gallery URL (vanity URL, e.g. `platform.com/~alias`) is a Paid Tier feature deferred to post-launch.

## EXIF and Shooting Context display

Each Post in the gallery displays:
- Auto-extracted EXIF metadata (shutter speed, aperture, ISO, focal length, camera make/model, date shot)
- Shooting Context (optional free text from the post owner)

This makes the gallery a learning resource, not just a portfolio.

## Aggregation

The gallery queries `post.owner_id` across all Groups — no denormalisation or separate copy of Post data. Pagination is required (no upper bound on Posts per Member).

## Deferred

- **Custom Gallery URL** — Paid Tier vanity URLs (`platform.com/~alias`). Do not build URL claim/reservation infrastructure in v1.
- **Thematic Galleries** — auto-generated galleries by Taxonomy tag across all Groups. Deferred post-launch.

## Key invariants

- Every Member has a gallery — created implicitly on registration, not on demand
- Full-resolution Masters are served only to logged-in Members (never publicly)
- No commerce UI on gallery pages (permanently out of scope — ADR-0002)

## Related

[[Verticals Index]] | [[Posts Vertical]] | [[Image Serving Vertical]] | [[Identity Vertical]]
