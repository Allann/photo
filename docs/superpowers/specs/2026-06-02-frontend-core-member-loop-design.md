# Frontend — Core Member Loop Design Spec

**Date:** 2026-06-02  
**Status:** Approved  

## Overview

A Next.js 14 web frontend for the core member loop: browse group taxonomy, register and sign in, post a photo to a group, and view a member gallery. Tech stack and visual direction are fixed by ADR-0004 and ADR-0007. This spec covers the first frontend vertical — it is intentionally scoped to the minimum experience a member needs and will be extended as backend verticals are delivered.

## Tech Stack

| Concern | Choice |
|---|---|
| Framework | Next.js 14 (TypeScript), App Router |
| Styling | Tailwind CSS + shadcn/ui (dark theme overrides) |
| Data fetching | TanStack Query v5 |
| Auth | NextAuth.js v5 with Keycloak OIDC provider |
| Hosting | Azure Static Web Apps |

## Visual Direction

**Black and white UI; images are the only source of colour.**

| Token | Value | Usage |
|---|---|---|
| Base background | `zinc-950` | Page background |
| Surface | `zinc-900` | Cards, panels, modals |
| Border | `zinc-800` | Dividers, card outlines |
| Primary text | `zinc-100` | Headings, body |
| Secondary text | `zinc-400` | Metadata, labels |
| Accent | `amber-500` | Appreciation hearts, primary CTAs, active nav indicators only |

All shadcn/ui components are overridden to this palette. No colour appears in structural UI — only in images and the single amber accent.

## App Structure

### Layout Shells

**Public shell** — used for taxonomy browser, group pages (read-only), and member galleries. Minimal header: logo (left), "Sign in" link (right). No sidebar. Accessible to unauthenticated guests.

**Authenticated shell** — wraps all pages requiring a signed-in member. Header with nav links (Groups, My Gallery, Upload) and a user avatar/menu. Responsive: sidebar on desktop, bottom nav on mobile.

### Route Structure

```
/                          → taxonomy browser (public)
/groups/[slug]             → group posts feed (public, read-only for guests)
/gallery/[memberId]        → member gallery (public thumbnails / full-res when logged in)
/post/new                  → upload form (authenticated)
/dashboard                 → member home feed (authenticated)
```

No `/login` route. Sign-in triggers Keycloak OIDC redirect and returns via NextAuth callback.

### Auth Protection

Next.js middleware protects `/dashboard` and `/post/*`. All other routes render publicly. Session state controls conditional rendering within shared pages (e.g. Appreciation button visible to guests but requires auth on click — redirects to Keycloak).

## Components

### Shared

| Component | Purpose |
|---|---|
| `<PhotoCard>` | Image (native aspect ratio), EXIF overlay on hover, appreciation count + button, member alias, group badge |
| `<GalleryGrid>` | Responsive masonry grid, lazy-loads images, resolves thumbnail vs master src from session state |
| `<TaxonomyTree>` | Collapsible geography/genre hierarchy, highlights active node, links to `/groups/[slug]` |
| `<GroupCard>` | Group name, taxonomy breadcrumb, member count, active/dormant status badge |
| `<ExifDisplay>` | Pill-style tags: shutter speed, aperture, ISO, focal length, make + model |
| `<UploadForm>` | Drag-and-drop zone, client-side pre-validation (JPG only, ≤ 25 MB), shooting context textarea, group selector, Critique Request checkbox, Owner Approved toggle, submit with progress indicator |

### Data Fetching Hooks (`lib/api/`)

All hooks wrap `fetch` and are consumed via TanStack Query.

```typescript
useGroups(taxonomyNodeId)   // GET /taxonomy/{id}/groups
useGallery(memberId)        // GET /members/{id}/gallery
usePosts(groupSlug)         // GET /groups/{slug}/posts
usePost(postId)             // GET /posts/{id}
```

Appreciation uses an optimistic mutation — count increments immediately, rolls back on API error.

## Pages

### `/` — Taxonomy Browser

Full-width two-column layout (stacks on mobile). Left: `<TaxonomyTree>`. Right: `<GroupCard>` grid for the selected node, rolling up child-node groups. Header CTA: "Join the community" → Keycloak sign-up. No auth required.

### `/groups/[slug]` — Group Page

Group name and taxonomy breadcrumb header. `<GalleryGrid>` of group posts below. Guests see owner-approved thumbnails only. Authenticated members see the full feed and an "Upload to this group" FAB. Appreciation button visible to all; requires auth to activate.

### `/post/new` — Upload

Focused single-purpose page (no sidebar). `<UploadForm>` centred. Group selector pre-filled if arriving from a group page via query param (`?group=slug`). On successful submit: redirect to the new post's group page.

### `/gallery/[memberId]` — Member Gallery

Member alias and stats header (post count, total appreciations). `<GalleryGrid>` of all member posts across groups. Guests see owner-approved thumbnails; logged-in members see full-res masters. Photo click opens a slide-out panel with `<ExifDisplay>` and shooting context.

### `/dashboard` — Member Home

Aggregated chronological feed from all joined groups. Same `<GalleryGrid>` component. Desktop: sidebar nav. Mobile: bottom nav. Links to Groups, My Gallery, Upload.

## Error & Loading States

- Skeleton cards during initial data load (matches `<PhotoCard>` dimensions, zinc-800 shimmer)
- Empty states per page: "No groups in this area yet" / "No posts yet" / "Gallery is empty"
- Upload errors surface inline in `<UploadForm>` (format rejection, size rejection from client pre-check; server-side `ImageValidationException` mapped to a user-readable message)
- Auth errors redirect to Keycloak; callback errors show a minimal error page

## Out of Scope

- Critique submission UI (Post module, issue #12)
- Events and Shoot Invites
- Moderation UI (remove post, remove member)
- AI Critique (post-launch, ADR-0005)
- Custom Gallery URLs (post-launch, ADR-0005)
- Native mobile app (ADR-0007)
- Site Admin UI
