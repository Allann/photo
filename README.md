# Photo — Australian Photography Community Platform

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
- [x] Architecture Decision Records (ADRs 0001–0007)
- [x] Tech stack decisions and privacy compliance strategy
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
| Auth | ASP.NET Core Identity + Clerk |
| Orchestration | .NET Aspire |
| Observability | OpenTelemetry (OTLP) |
| Hosting | Azure |

## Project Structure

```
photo/
├── photo.AppHost/          # .NET Aspire host — entry point for the distributed app
├── photo.ServiceDefaults/  # Shared library: OpenTelemetry, health checks, resilience
├── docs/                   # ADRs, PRD, data model, competitor analysis
└── CONTEXT.md              # Product terminology guide (read before contributing)
```

## Documentation

| Document | Description |
|---|---|
| [docs/domain-model-rules.md](docs/domain-model-rules.md) | Rules for writing domain objects — value objects, state machines, aggregates, forbidden patterns |
| [docs/ubiquitous-language.md](docs/ubiquitous-language.md) | Canonical term definitions for all domain concepts — normative for code, schema, and UI copy |
| [docs/prd-v1-mvp.md](docs/prd-v1-mvp.md) | Full product requirements with user stories and module boundaries |
| [docs/data-model.md](docs/data-model.md) | PostgreSQL schema, entity relationships, and group lifecycle state machine |
| [CONTEXT.md](CONTEXT.md) | Preferred terminology quick-reference (e.g. "Group" not "Club", "Appreciation" not "Like") |
| [docs/0004-tech-stack-and-hosting.md](docs/0004-tech-stack-and-hosting.md) | Tech stack rationale |
| [docs/0005-mvp-boundary.md](docs/0005-mvp-boundary.md) | MVP scope — what ships v1 vs. what is deferred |
| [docs/0006-privacy-act-compliance-v1.md](docs/0006-privacy-act-compliance-v1.md) | Australian Privacy Act compliance decisions |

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

Read [CONTEXT.md](CONTEXT.md) before writing any user-facing copy or API naming — terminology is intentional throughout the codebase.
