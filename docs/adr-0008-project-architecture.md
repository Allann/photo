# ADR-0008: Project Architecture — Modular Monolith, Vertical Slices, Minimal APIs

**Status:** Decided  
**Date:** 2026-05-28

## Context

The solution requires a C# backend API. We needed to decide on project structure, the approach to cross-cutting concerns, how feature code is organised, and how the data access layer works.

## Decisions

### 1. Four-project layout

```
photo.Domain          Pure domain layer: value objects, aggregates, state machines,
                      domain interfaces. No infrastructure references.

photo.Infrastructure  EF Core DbContext, repository implementations, blob storage,
                      image processing. References photo.Domain.

photo.Api             ASP.NET Core Minimal API. Feature endpoints, handlers, and
                      request/response DTOs. References photo.Domain and
                      photo.Infrastructure.

photo.Tests           Integration tests using xUnit and Testcontainers.
                      References photo.Api and photo.Infrastructure.
```

Dependency rule: outer layers reference inner layers; inner layers never reference outer layers. `photo.Domain` has zero project references.

### 2. Vertical slice organisation in photo.Api

Feature code lives under `photo.Api/Features/{FeatureName}/`. Each slice contains its own endpoint registration, handler, and DTOs — a complete vertical cut through the application layer with no cross-slice dependencies.

```
photo.Api/
└── Features/
    ├── Health/
    │   └── HealthEndpoints.cs
    ├── Taxonomy/
    │   ├── BrowseTaxonomyHandler.cs
    │   ├── CreateNodeHandler.cs
    │   └── TaxonomyEndpoints.cs
    └── Posts/
        ├── UploadPostHandler.cs
        └── PostEndpoints.cs
```

Each slice follows a consistent pattern:
- `{Feature}Endpoints.cs` — static class with a `Map{Feature}Endpoints` extension method that registers routes on `IEndpointRouteBuilder`
- `{Operation}Handler.cs` — injected directly into the endpoint delegate via DI; orchestrates domain types and infrastructure

### 3. No MediatR

MediatR is not used. Cross-cutting concerns are handled by:
- **Middleware** — global HTTP-level policies (exception handling, correlation IDs, logging)
- **Endpoint filters** — per-route concerns (input validation, auth checks)
- **Direct handler injection** — business logic is in handler classes injected via DI

See: https://allann.github.io/blog/2025/04/15/mediator/

### 4. EF Core 10 with PostgreSQL (Npgsql)

EF Core 10.0.8 with `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.1. `PhotoDbContext` lives in `photo.Infrastructure/Data/`. Entity type configurations are discovered automatically via `ApplyConfigurationsFromAssembly`.

The connection string is read from `ConnectionStrings:photo` in configuration. When running via the Aspire AppHost, this is injected automatically by the PostgreSQL resource reference. In development without Aspire, it falls back to `appsettings.Development.json`.

Migrations are managed via `dotnet ef` in the `photo.Infrastructure` project.

### 5. Testcontainers for integration tests

`Testcontainers.PostgreSql` 4.12.0 spins up a real PostgreSQL 17 container per test run. `PhotoApiFactory` extends `WebApplicationFactory<Program>` and replaces the `PhotoDbContext` registration with one pointing at the container. This ensures tests run against a real database engine with no mocks at the data layer.

### 6. .NET Aspire for local orchestration

`photo.AppHost` orchestrates the API and PostgreSQL database using .NET Aspire. It injects the PostgreSQL connection string into the API via Aspire service resource references. The API waits for PostgreSQL to be healthy before starting (`WaitFor`).

## Consequences

- No shared kernel or common libraries between modules — each feature slice is self-contained
- Adding a new feature requires creating a new folder under `Features/` and calling `Map{Feature}Endpoints` from `Program.cs` — no pipeline registration needed
- Domain layer is testable in isolation without any infrastructure setup
- Integration tests require Docker for Testcontainers; CI must have a Docker daemon available
