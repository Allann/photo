# Full-resolution images are never served publicly; all served images carry visible and invisible watermarks

Member image protection is the governing principle for all image serving decisions. Full-resolution images are never served to unauthenticated viewers under any circumstances — including Member Gallery pages with custom URLs. Public views (thumbnails, group browse, thematic galleries) are low-resolution, owner-approved, and require no login. Logged-in members receive medium resolution. Full resolution is available only to logged-in members viewing a Member Gallery.

All served images carry a visible watermark (owner alias, site URL, date) and invisible Content Credentials (C2PA standard) regardless of quality tier. Watermarks are applied at serve time, not burned into stored originals.

## Consequences

- An image pipeline is required that can produce multiple quality variants from a single stored original.
- The image serving layer — not the storage layer — is responsible for applying watermarks and C2PA embedding.
- Explicit owner consent is a prerequisite for any public visibility: Owner Approval on a Post (Group browse, Thematic Galleries) or Exhibiting a Work (Member Gallery). Without it the image is member-only regardless of quality tier.
- Non-members visiting a Paid Tier Member's Member Gallery see that Member's Exhibited Works at medium quality, watermarked (this is the Paid Tier's "higher Image Quality Tier"); login (free membership) is still required for full resolution. Masters are the same size for every tier.
