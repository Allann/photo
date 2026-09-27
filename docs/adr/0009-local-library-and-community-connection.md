# ADR-0009: Local Library and Optional Community Connection

**Status:** Decided  
**Date:** 2026-09-27  
**Amended:** 2026-09-27 — connection made free for all Members (originally a paid value proposition); JPG-only uploads for every tier.

## Context

Talovyn Community is a hosted platform for sharing photographs and receiving critique. A photographer also needs a private, capable way to browse, organise, and classify their complete personal image library without uploading it to a hosted product.

The former Lap desktop code provides the starting point for that local experience. Its name and project layout do not describe its role in the combined product. The community platform and local library also have incompatible ownership, privacy, persistence, and availability requirements.

## Decision

The repository will contain two product surfaces under the Talovyn name:

```
Photo.Library       Local-first catalog, media processing, and classification module.
Photo.Desktop       Avalonia host for a photographer's local library.
Photo.Community.*   Hosted sharing, critique, groups, events, and identity modules.
```

Existing hosted projects may retain their current `Photo.*` names during the migration. If they are renamed later, use `Photo.Community.Domain`, `Photo.Community.Infrastructure`, and `Photo.Community.Api`. Do not introduce a generic `Photo.UI` namespace: the runtime host is part of the name (`Photo.Desktop` or `Photo.Web`).

`Photo.Library` owns local folders, its local catalog, derived previews, classification data, and local machine concerns. `Photo.Community` owns accounts, uploaded copies, posts, critique, groups, and hosted persistence. Neither product surface reads or writes the other's database.

The initial integration is an explicit Community connection seam from `Photo.Desktop`. A user selects specific local images and chooses one of two actions: request critique or share to a Community group. Only those selected images and their deliberately chosen metadata cross the seam. Connection, authentication, upload progress, retry, and server responses are implementation details behind that small interface.

The Community connection is available to every Member, including the Free Tier. Local library management remains independently useful without an account. The Paid Tier is differentiated by what a Member can do with shared Works (such as unlimited Exhibited Works), not by access to the connection. Pricing, payments, and entitlement rules are not introduced into `Photo.Library` and require their own decision before implementation.

Only JPG images cross the seam, for every tier. RAW and other formats are never uploaded. Desktop may render a JPG from any local source — RAW, HEIC, or a locally edited image — and upload only that rendered JPG, carrying across the capture settings Community displays.

## Consequences

- A native desktop application is now an intentional product surface; ADR-0007's web-first position applies to Photo Community, not the entire product.
- The local library can work offline and without an account.
- The hosted service cannot discover or access unselected local images.
- Sync is not implied. Images cross in one direction only: selective upload. Desktop may read back the hosted status of Works it shared (Versions, Posts, Critique activity) to show in the Community Collection; importing, mirroring, or bulk synchronisation of images still require separate decisions.
- The merge must verify provenance and licensing for every imported Lap-derived file before it is committed to the Photo repository.
