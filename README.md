# Talovyn — Australian Photography Community Platform

[![CI](https://github.com/Allann/photo/actions/workflows/ci.yml/badge.svg)](https://github.com/Allann/photo/actions/workflows/ci.yml)

A community platform built for local Australian photography groups. Designed around human connection, peer critique, and real-world meetups — not algorithmic feeds or engagement metrics.

## What It Is

Talovyn gives photographers two connected, intentionally separate experiences:

- **Talovyn Desktop** is a private, local-first application for browsing, organising, and classifying a personal image library.
- **Talovyn Community** is the optional hosted service for selectively sharing images, requesting critique, and joining photography groups.

Talovyn Community gives small, geographically-scoped photography communities a structured home to:

- Share work and maintain a personal gallery across groups
- Give and receive structured peer critique (Technical + Subjective dimensions)
- Coordinate events (formal) and shoot invites (informal)
- Browse group feeds rolled up through a geography/genre taxonomy

The platform is deliberately community-first. Groups earn autonomy by meeting membership thresholds; feeds follow the taxonomy tree, not engagement signals; images are served at quality tiers by viewer role with privacy-preserving EXIF stripping at ingest time.

## Product model

Your library remains local by default. Connecting Talovyn Desktop to Talovyn Community is optional: it lets a photographer choose individual images to upload for a critique request or a community post. The hosted service never indexes, manages, or gains access to the rest of the local library.

The connection is free for every Member. Local library management remains useful on its own, without an account; the Paid Tier adds more to the hosted side (such as unlimited Exhibited Works in the Member Gallery), not access to the connection. Only JPG images are ever uploaded — RAW files never leave the desktop. Pricing, entitlements, and payment implementation are deliberately separate from the local catalog and will be designed before launch.

## Status

**Design-complete, implementation in progress.**

- [x] Product vision, PRD, and 64 user stories
- [x] Full PostgreSQL data model
- [x] Architecture Decision Records (ADRs 0001–0011)
- [x] Tech stack decisions and privacy compliance strategy
- [x] Multi-context repo structure (CONTEXT-MAP.md + per-context CONTEXT.md files)
- [x] Modular monolith scaffold: Domain, Infrastructure, Api, Tests projects
- [x] .NET Aspire application host scaffolding
- [x] Shared service defaults (OpenTelemetry, health checks, resilience)
- [ ] Domain services (Taxonomy, Groups, Posts, Critique, Events, Identity)
- [ ] ASP.NET Core API endpoints
- [ ] Next.js community web frontend
- [ ] Talovyn Desktop local library application (Avalonia)
- [ ] Optional Desktop-to-Community connection for selective upload, critique requests, and sharing
  - [x] Sign in to Community from Desktop (system browser, PKCE) and Share selected images as new Works
  - [x] Remove from Community (deletes the hosted Version, never the local file)
  - [ ] Share dialog (Versions, Exhibit, Post to Groups), status sync and Community Tags, Series
- [ ] Image ingest and processing pipeline

## Tech Stack

| Layer | Technology |
|---|---|
| Backend API | ASP.NET Core (.NET 10) |
| Frontend | Next.js (TypeScript) |
| Database | PostgreSQL (Azure) |
| Image Storage | Azure Blob Storage |
| Image Processing | Azure Container Apps |
| Auth | Keycloak (OIDC/JWT) + Keycloak.AuthServices |
| Orchestration | .NET Aspire |
| Observability | OpenTelemetry (OTLP) |
| Hosting | Azure |

## Project Structure

```
photo/
├── photo.AppHost/              # .NET Aspire host — entry point for the distributed app
├── photo.ServiceDefaults/      # Shared library: OpenTelemetry, health checks, resilience
├── photo.Domain/               # Pure domain layer: value objects, aggregates, state machines
├── photo.Infrastructure/       # EF Core, repositories, blob storage, image processing
├── photo.Api/                  # ASP.NET Core Minimal API — vertical feature slices
│   └── Features/
│       ├── Identity/           # Members, roles, account lifecycle
│       ├── Taxonomy/           # Node hierarchy, feed roll-up, reparent proposals
│       ├── Groups/             # Group lifecycle and membership
│       ├── Works/              # Works, Versions, Shooting Context, the private Studio
│       ├── Posts/              # A Version of a Work posted to a Group, EXIF metadata, moderation flags
│       ├── ImageIngest/        # Upload validation, EXIF stripping, Master/Thumbnail storage
│       ├── ImageServing/       # Quality tiers, watermarking, access control
│       ├── Critique/           # Appreciation, structured critique, AI critique (post-launch)
│       ├── Events/             # Formal Events and informal Shoot Invites
│       └── MemberGallery/      # Per-member portfolio aggregation
├── photo.Library/               # Local-first catalog, media pipeline, and image classification
├── photo.Desktop/               # Avalonia desktop host for the personal photo library
├── photo.Tests/                # Integration tests (xUnit + Testcontainers)
├── Photo.Library.Tests/        # Local catalog and media tests
├── Photo.Desktop.Tests/        # Desktop tests (Community sign-in protocol)
├── docs/                       # ADRs, PRD, data model, competitor analysis
└── CONTEXT-MAP.md              # Bounded context index — start here for terminology
```

## Documentation

| Document | Description |
|---|---|
| [CONTEXT-MAP.md](CONTEXT-MAP.md) | Bounded context index — nine contexts, their language, and how they relate |
| [docs/domain-model-rules.md](docs/domain-model-rules.md) | Rules for writing domain objects — value objects, state machines, aggregates, forbidden patterns |
| [docs/ubiquitous-language.md](docs/ubiquitous-language.md) | Canonical term definitions for all domain concepts — normative for code, schema, and UI copy |
| [docs/prd-v1-mvp.md](docs/prd-v1-mvp.md) | Full product requirements with user stories and module boundaries |
| [docs/data-model.md](docs/data-model.md) | PostgreSQL schema, entity relationships, and group lifecycle state machine |
| [docs/adr/](docs/adr/) | Architecture Decision Records (system-wide); context-specific ADRs live alongside each feature |
| [docs/adr/0009-local-library-and-community-connection.md](docs/adr/0009-local-library-and-community-connection.md) | Local-first desktop library and optional hosted Community connection |
| [docs/adr/0010-group-admins-must-be-paid-tier.md](docs/adr/0010-group-admins-must-be-paid-tier.md) | Group Admins must hold the Paid Tier; the role ends on lapse |
| [docs/adr/0011-paid-tier-members-start-groups.md](docs/adr/0011-paid-tier-members-start-groups.md) | Paid Tier Members start their own Groups and become their Group Admin |
| [docs/adr-0008-project-architecture.md](docs/adr-0008-project-architecture.md) | Modular monolith, vertical slices, no MediatR, EF Core 10, Testcontainers |
| [docs/ui-regression-testing.md](docs/ui-regression-testing.md) | Playwright-based UI regression-test strategy and AI implementation instructions |

## Getting Started

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [.NET Aspire workload](https://learn.microsoft.com/en-us/dotnet/aspire/fundamentals/setup-tooling)

```bash
dotnet workload install aspire
```

### Run the App Host

```bash
cd photo.AppHost
dotnet run
```

The Aspire dashboard will be available at the URL shown in the terminal output.

### Sample data for local testing

On an empty database the API seeds a small Community (development only; the AppHost sets `DevSeed__Enabled`):
four Groups under a Landscape / Urban / Nature taxonomy, about a dozen Works with generated landscape images,
Posts with Critiques and Appreciation, a Follow-up, a Series and an upcoming Event. Every seed Member signs in on
the web (or Desktop) with the password `P@ssword1!`:

| Email | Alias | Role |
|---|---|---|
| `wren@talovyn.test` | Wren | Site Admin, Paid Tier, Group Admin of Mountain Air |
| `marlow@talovyn.test` | Marlow | Paid Tier, Group Admin of Coastal Light |
| `juniper@talovyn.test` | Juniper | Free Tier |
| `oskar@talovyn.test` | Oskar | Free Tier |
| `priya@talovyn.test` | Priya | Free Tier |

Signed in as a Site Admin (Wren), the header shows **Site Admin** (`/admin`): add taxonomy nodes, create, rename,
link and archive Groups, appoint and dismiss Group Admins, and review reparent proposals.
Paid Tier Members (Wren, Marlow) can also **+ Start a Group** from the home page and become its Group Admin.

### Becoming a Site Admin

The Site Admin is the `SiteAdmin` realm role in Keycloak. There are three ways to get it:

1. **Development:** sign in as `wren@talovyn.test` (the seed gives Wren the role).
2. **A fresh platform:** set `SiteAdmin__BootstrapEmail` (config `SiteAdmin:BootstrapEmail`) on the API. While nobody
   holds the role, that Member becomes the Site Admin when the API starts or as soon as they register.
3. **From the app:** a Site Admin opens **Site Admin → Site Admins**, finds the Member and chooses **Make Site Admin**
   (or **Revoke**; the last Site Admin cannot be removed). As a fallback, the Keycloak admin console works too:
   realm **photo** → **Users** → the Member → **Role mapping** → assign `SiteAdmin`.

A new or removed role takes effect the next time that Member signs in.

The seed runs once; to start over, delete the `postgres`, `storage` and `keycloak` data volumes (Keycloak also re-imports
`photo.AppHost/Realms/photo-realm.json` only onto an empty volume).

### Sharing from Talovyn Desktop

In Talovyn Desktop open **Settings → Community → Sign in to Community**; the system browser opens the Keycloak
sign-in page and returns to Desktop on a loopback address. The session's refresh token is kept in the Windows
Credential Manager. Then select images and choose **Share to Community…** from the context menu. Desktop renders
a JPG locally (from RAW, HEIC or an edited file; at most 2400 px, GPS removed, capture settings kept), uploads it
with a share key so a retry never creates a second Work, and lists the file in the protected **Community**
collection with its status (Queued → Uploading → Live, or Failed). Run through the AppHost, Desktop is pointed at
the running API and Keycloak automatically.

To unshare, select the files (for example in the **Community** collection) and choose **Remove from Community…**.
Desktop shows what goes with them (Posts, Critiques), then deletes the hosted Version, or the Work if it was the
only Version, and takes the file out of the collection. The file on disk, its tags and edits are not touched. A
Share whose Work no longer exists in Community (after a database reset, say) is simply forgotten.

## Key Design Decisions

- **Privacy first:** GPS and device serial EXIF data stripped at ingest, not serve time. Originals are never stored.
- **No full-resolution public access:** Images are served at quality tiers — thumbnail for anonymous visitors, medium for logged-in members, full resolution only in member galleries.
- **Two event types, never merged:** Formal *Events* (Group Admin-created, structured RSVP) and informal *Shoot Invites* (any member, lightweight response) serve different social purposes.
- **Taxonomy is permanent:** The geography/genre tree is structural and never modified. Groups have a lifecycle (Active → Dormant → Archived); the taxonomy does not.
- **No commerce:** Print sales, bookings, commissions, and affiliate links are explicitly out of scope (ADR-0002).
- **Two product surfaces:** Talovyn Community is responsive web-first; Talovyn Desktop is a native local-library application. They connect only through explicit, user-selected uploads.

## Contributing

Read [CONTEXT-MAP.md](CONTEXT-MAP.md) before writing any user-facing copy, API naming, or schema identifiers. Each bounded context has its own `CONTEXT.md` under `photo.Api/Features/<Context>/` — read the one relevant to the area you're working in. Terminology is intentional throughout the codebase.
