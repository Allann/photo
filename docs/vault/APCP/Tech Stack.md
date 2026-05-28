# Tech Stack

**ADR**: `docs/adr/0004-tech-stack-and-hosting.md`

## Solution projects

| Project | SDK | Role |
|---|---|---|
| `photo.AppHost` | Aspire.AppHost 13.3.5 | Orchestration — wires services and env vars for local dev |
| `photo.ServiceDefaults` | Microsoft.NET.Sdk | Shared Aspire config: OpenTelemetry, resilience, service discovery |
| `photo.Api` | Microsoft.NET.Sdk.Web | ASP.NET Core API — entry point, endpoint mapping, middleware |
| `photo.Domain` | Microsoft.NET.Sdk | Domain entities, value objects, typed IDs — no infrastructure deps |
| `photo.Infrastructure` | Microsoft.NET.Sdk | EF Core DbContext, configurations, migrations |
| `photo.Tests` | Microsoft.NET.Sdk | xUnit integration tests via Testcontainers |

All projects target **net10.0**, nullable enabled, implicit usings enabled.

---

## Backend

| Concern | Choice | Version |
|---|---|---|
| Language | C# 13 | — |
| Runtime | .NET 10 | — |
| Web framework | ASP.NET Core | 10.0 |
| ORM | EF Core | 10.0.8 |
| DB provider | Npgsql (PostgreSQL) | 10.0.2 |
| Orchestration (local) | .NET Aspire | 13.3.5 |
| Observability | OpenTelemetry (OTLP) | 1.15.x |
| Resilience | Microsoft.Extensions.Http.Resilience | 10.6.0 |
| Service discovery | Microsoft.Extensions.ServiceDiscovery | 10.6.0 |

---

## Frontend

| Concern | Choice |
|---|---|
| Framework | Next.js (TypeScript) |
| Hosting | Azure Static Web Apps |
| Design target | Mobile-first responsive web (ADR-0007) |
| Post-launch native app | React Native (shares component logic — deferred) |

---

## Database

| Concern | Choice |
|---|---|
| Engine | PostgreSQL |
| Hosting | Azure (managed PostgreSQL) |
| Schema management | EF Core Migrations (`photo.Infrastructure`) |
| Local dev | Aspire-provisioned PostgreSQL container |
| Test isolation | Testcontainers.PostgreSql 4.12.0 |

See [[EF Core Migrations Infrastructure]] for CLI commands and auto-migration behaviour.

---

## Infrastructure and hosting (Azure)

| Concern | Service |
|---|---|
| API | Azure App Service or Container Apps |
| Frontend | Azure Static Web Apps |
| Image storage | Azure Blob Storage |
| Image processing + AI inference | Azure Container Apps (GPU-capable) |
| Database | Azure Database for PostgreSQL |

All image serving, watermarking, and C2PA embedding runs in Container Apps — not in the API or frontend (ADR-0003).

---

## Auth

Keycloak (OIDC/JWT) with `Keycloak.AuthServices.Authentication` in `photo.Api`, plus Keycloak admin/token integration in `photo.Infrastructure` for registration and login flows.

---

## AI / Inference

Self-hosted vision model (primary) with cloud API fallback (ADR-0001).  
Abstracted behind a service interface so the model can be swapped without application changes.  
All AI-generated critique is labelled as AI-sourced in the UI — product requirement.

---

## Testing

| Tool | Purpose |
|---|---|
| xUnit 2.9.3 | Test runner |
| Microsoft.AspNetCore.Mvc.Testing 10.0.8 | `WebApplicationFactory` for integration tests |
| Testcontainers.PostgreSql 4.12.0 | Real PostgreSQL per test run |
| coverlet.collector 10.0.1 | Code coverage collection |

---

## CI/CD

| Concern | Choice |
|---|---|
| Platform | GitHub Actions |
| Workflow | `.github/workflows/ci.yml` |
| Triggers | Push to `main`; pull requests targeting `main` |
| Build | `dotnet build photo.slnx --configuration Release` |
| Test | `dotnet test photo.slnx --configuration Release` + coverlet coverage collection |
| Test database | Testcontainers.PostgreSql — spins up a real PostgreSQL container per run, no external DB required |
| Runner | `ubuntu-latest` (Docker available for Testcontainers) |
| Aspire workload | Installed via `dotnet workload install aspire` before build |

---

## Key constraints

- **Full-res images never served publicly** — enforced at the serving layer (ADR-0003)
- **No commerce features** — permanently out of scope (ADR-0002)
- **Australian Privacy Act 1988** — GPS/serial stripped at ingest, account deletion from day one (ADR-0006)
- **No MediatR** — direct DI + endpoint filters + middleware

---

## Related

[[APCP Index]] | [[EF Core Migrations Infrastructure]] | [[Domain Rules]] | [[Domain Entities]] | [[Verticals Index]]
