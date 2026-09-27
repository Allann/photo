# Image Serving

Handles all image delivery. Applies quality tiers and the Visible Watermark at serve time, enforces the public-visibility gate (Owner Approval or Exhibited) for unauthenticated viewers, and never exposes full-resolution images publicly. Watermarks are applied at serve time and are never burned into stored files.

## Language

**Image Quality Tier**:
The resolution and quality level at which an image is served, determined by the viewer's authentication state and context:
- **Public (not logged in):** Thumbnail quality only; the Post must be Owner Approved, or the Work Exhibited
- **Public, Paid Tier Member Gallery:** Medium resolution for the Exhibited Works of a Paid Tier Member
- **Member (logged in):** Medium resolution (derived from Master); any Post the Member may see
- **Member Gallery + logged in:** Full resolution from Master

Full resolution is never served publicly under any circumstances. This rule is enforced at the serving layer, not assumed at the storage layer.
_Avoid_: Image size, resolution tier, download quality

**Visible Watermark**:
A text overlay applied to all served images containing the owner's Alias, the site URL, and the serve date. Applied at serve time — never burned into stored Masters or Thumbnails. This allows the watermark format to be updated without reprocessing stored images.
_Avoid_: Watermark (alone — too vague), branding overlay

**Content Credentials**:
Invisible cryptographic provenance data embedded into served image files using the C2PA standard. Survives most edits and re-saves. Deferred to post-launch.
_Avoid_: Steganography, invisible watermark, digital fingerprint, C2PA (in product/UI language)
