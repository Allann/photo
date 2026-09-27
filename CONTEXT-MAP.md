# Context Map

Nine hosted bounded contexts cover Talovyn Community. Talovyn Desktop's local `Library` module is separate from these contexts; its only planned connection is explicit selected-image upload through a narrow Community connection seam. System-wide ADRs live in `docs/adr/`; context-specific decisions live in `photo.Api/Features/<Context>/docs/adr/`.

## Contexts

- [Identity](./photo.Api/Features/Identity/CONTEXT.md) — member registration, roles, and account lifecycle
- [Taxonomy](./photo.Api/Features/Taxonomy/CONTEXT.md) — immutable node hierarchy and feed roll-up
- [Groups](./photo.Api/Features/Groups/CONTEXT.md) — group lifecycle and membership
- [Posts](./photo.Api/Features/Posts/CONTEXT.md) — photo post creation, metadata, and moderation flags
- [Image Ingest](./photo.Api/Features/ImageIngest/CONTEXT.md) — upload validation, EXIF stripping, and derived-image storage
- [Image Serving](./photo.Api/Features/ImageServing/CONTEXT.md) — quality tiers, watermarking, and access control at serve time
- [Critique](./photo.Api/Features/Critique/CONTEXT.md) — appreciation, structured critique, and AI critique
- [Events](./photo.Api/Features/Events/CONTEXT.md) — formal events and informal shoot invites
- [Member Gallery](./photo.Api/Features/MemberGallery/CONTEXT.md) — per-member portfolio aggregation

## Relationships

- **Identity → Groups**: `Member` is the subject of `Membership`; `Group Admin` role is scoped per Group and appointed by `Site Admin`
- **Identity → Posts**: `Member` owns a `Post`; `Account Deletion` anonymises or removes Posts
- **Taxonomy → Groups**: A `Group` links to one or more `Taxonomy Nodes`; `Feed Roll-up` follows `Node` ancestry paths regardless of Group lifecycle state
- **Groups → Posts**: A `Post` belongs to one `Group`; a `Group Admin` can remove a `Post`
- **Groups → Events**: `Events` and `Shoot Invites` are scoped to a `Group`; only a `Group Admin` can create an `Event`
- **Posts → Image Ingest**: `Post` creation triggers the `Image Ingest` pipeline, which produces a `Master` and a `Thumbnail`
- **Image Ingest → Image Serving**: `Image Serving` reads `Masters` and `Thumbnails` produced by `Image Ingest`, applying the `Visible Watermark` and `Image Quality Tier` at serve time
- **Posts → Critique**: `Critique` is submitted on a `Post` with a `Critique Request` flag; `Appreciation` is available on any `Post`
- **Posts → Member Gallery**: `Member Gallery` aggregates all `Posts` owned by a `Member` across all `Groups`
