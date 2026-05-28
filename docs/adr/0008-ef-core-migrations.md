# ADR 0008 — Database Migration Tooling: EF Core Migrations

**Date:** 2026-05-28  
**Status:** Accepted  
**Deciders:** Allan Nielsen

---

## Context

Issue #3 requires establishing database migration tooling before any schema work begins. The baseline schema (lookup tables, taxonomy layer, group layer) is defined in `docs/data-model.md` and must be applied to:

- A local PostgreSQL instance during development startup
- A Testcontainers PostgreSQL instance in CI integration tests

Candidates evaluated:

| Tool | Notes |
|---|---|
| **EF Core Migrations** | First-class .NET tool, already a dependency for ORM, generates versioned C# migration files, integrates with Testcontainers via `MigrateAsync()` |
| Fluent Migrator | Standalone migration runner, requires a separate project, no ORM benefit |
| Raw SQL scripts | Maximum control, no tooling overhead, but requires a custom runner and schema tracking table |
| DbUp | Lightweight SQL script runner, good for teams that prefer SQL-first, adds a dependency |

## Decision

**Use EF Core Migrations** (`dotnet ef migrations add …` / `context.Database.MigrateAsync()`).

Rationale:

1. EF Core is already the chosen ORM (see ADR 0004). Adding a separate migration tool creates two sources of truth for schema state.
2. Entity configurations serve as the authoritative schema definition; migrations are auto-generated from diffs — no hand-maintaining a separate migration DSL.
3. `MigrateAsync()` is a single call that integrates directly into the Testcontainers fixture, requiring no extra runner process.
4. Seed data for lookup tables (via `modelBuilder.Entity<T>().HasData(...)`) is versioned alongside the schema, not in a separate seed script.
5. The `__EFMigrationsHistory` table provides out-of-the-box idempotency — migrations only run once.

## Consequences

- **Migration assembly** is `photo.Infrastructure`. The `dotnet ef` CLI must be run against that project (with `--startup-project photo.Api`).
- **Development startup** applies pending migrations automatically via `MigrateAsync()` in `Program.cs` (non-production only).
- **Testcontainers** integration tests call `MigrateAsync()` after the PostgreSQL container starts.
- **Production** deployments must apply migrations explicitly (e.g., a dedicated migration job or startup hook) — auto-migration in production is intentionally excluded.
- Hand-editing generated migration files is permitted only to add SQL that EF Core cannot express (e.g., partial indexes, triggers). Any such edits must be documented with an inline comment.
