# Image Serving Vertical

**Context document**: `photo.Api/Features/ImageServing/CONTEXT.md`
**Feature slice**: `photo.Api/Features/ImageServing/`
**Infrastructure**: Azure Container Apps (persistent — same constraint as [[Image Ingest Vertical]])

Handles all image delivery. Applies quality tiers and the Visible Watermark at serve time, enforces the Owner Approval gate, and guarantees full-resolution images are never served publicly.

## Quality tier rules

| Viewer context | Quality | Source | Owner Approval required |
|---|---|---|---|
| Public (not logged in) | Thumbnail | Thumbnail blob | Yes |
| Member (logged in) | Medium | Derived from Thumbnail | No |
| Member Gallery + logged in | Full resolution | Master blob | No |

**Full resolution is never served publicly under any circumstances.** This rule is enforced here at the serving layer — it must not be assumed at the storage layer or left to callers.

## Visible Watermark

Applied at serve time to every served image:
- Owner's Alias
- Site URL
- Serve date

Never burned into stored Masters or Thumbnails. This means the watermark format can be changed without reprocessing stored blobs.

## Owner Approval gate

If `post.owner_approved = false`, the image is **never** served to unauthenticated (public) viewers regardless of quality tier. Logged-in Members can see unapproved posts.

## Deferred

**Content Credentials (C2PA)** — invisible cryptographic provenance data embedded into served files. Deferred to post-launch. Do not build infrastructure for this in v1.

## Key invariants

- Watermark is applied at serve time, never at storage time
- Full-res Master is served only to logged-in Members viewing a Member Gallery
- Owner Approval gate is absolute for public viewers — no bypass path

## Test priorities

- Quality tier selection: public → thumbnail, member → medium, gallery member → full-res
- Owner Approval gate: unapproved images return 403/redirect regardless of tier when viewer is unauthenticated
- Watermark application: assert watermark fields present in served output

## Related

[[Verticals Index]] | [[Image Ingest Vertical]] | [[Posts Vertical]] | [[Member Gallery Vertical]]
