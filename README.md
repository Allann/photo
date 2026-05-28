# Photo — Australian Photography Community Platform

[![CI](https://github.com/Allann/photo/actions/workflows/ci.yml/badge.svg)](https://github.com/Allann/photo/actions/workflows/ci.yml)

A community platform built for local Australian photography groups. Designed around human connection, peer critique, and real-world meetups — not algorithmic feeds or engagement metrics.

## What It Is

Photo gives small, geographically-scoped photography communities a structured home to:

- Share work and maintain a personal gallery across groups
- Give and receive structured peer critique (Technical + Subjective dimensions)
- Coordinate events (formal) and shoot invites (informal)
- Browse group feeds rolled up through a geography/genre taxonomy

The platform is deliberately community-first. Groups earn autonomy by meeting membership thresholds; feeds follow the taxonomy tree, not engagement signals; images are served at quality tiers by viewer role with privacy-preserving EXIF stripping at ingest time.

## Status

**Design-complete, implementation in progress.**

- [x] Product vision, PRD, and 64 user stories
- [x] Full PostgreSQL data model
- [x] Architecture Decision Records (ADRs 0001–0008)
- [x] Tech stack decisions and privacy compliance strategy
- [x] Multi-context repo structure (CONTEXT-MAP.md + per-context CONTEXT.md files)
- [x] Modular monolith scaffold: Domain, Infrastructure, Api, Tests projects
- [x] .NET Aspire application host scaffolding
- [x] Shared service defaults (OpenTelemetry, health checks, resilience)
- [ ] Domain services (Taxonomy, Groups, Posts, Critique, Events, Identity)
- [ ] ASP.NET Core API endpoints
- [ ] Next.js frontend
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
│       ├── Posts/              # Photo posts, EXIF metadata, moderation flags
│       ├── ImageIngest/        # Upload validation, EXIF stripping, Master/Thumbnail storage
│       ├── ImageServing/       # Quality tiers, watermarking, access control
│       ├── Critique/           # Appreciation, structured critique, AI critique (post-launch)
│       ├── Events/             # Formal Events and informal Shoot Invites
│       └── MemberGallery/      # Per-member portfolio aggregation
├── photo.Tests/                # Integration tests (xUnit + Testcontainers)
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
| [docs/adr-0008-project-architecture.md](docs/adr-0008-project-architecture.md) | Modular monolith, vertical slices, no MediatR, EF Core 10, Testcontainers |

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

## Key Design Decisions

- **Privacy first:** GPS and device serial EXIF data stripped at ingest, not serve time. Originals are never stored.
- **No full-resolution public access:** Images are served at quality tiers — thumbnail for anonymous visitors, medium for logged-in members, full resolution only in member galleries.
- **Two event types, never merged:** Formal *Events* (Group Admin-created, structured RSVP) and informal *Shoot Invites* (any member, lightweight response) serve different social purposes.
- **Taxonomy is permanent:** The geography/genre tree is structural and never modified. Groups have a lifecycle (Active → Dormant → Archived); the taxonomy does not.
- **No commerce:** Print sales, bookings, commissions, and affiliate links are explicitly out of scope (ADR-0002).
- **No native app:** Responsive web-first. A single product that works well on mobile (ADR-0007).

## Contributing

Read [CONTEXT-MAP.md](CONTEXT-MAP.md) before writing any user-facing copy, API naming, or schema identifiers. Each bounded context has its own `CONTEXT.md` under `photo.Api/Features/<Context>/` — read the one relevant to the area you're working in. Terminology is intentional throughout the codebase.
