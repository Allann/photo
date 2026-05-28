# EF Core Migrations Infrastructure

**ADR**: `docs/adr/0008-ef-core-migrations.md`
**Migration assembly**: `photo.Infrastructure`
**Startup project for CLI**: `photo.Api`

## Decision

EF Core Migrations chosen over Fluent Migrator, DbUp, or raw SQL scripts. EF Core is already the ORM — keeping migrations co-located avoids two sources of truth for schema state.

## Running migrations (CLI)

```bash
dotnet ef migrations add <MigrationName> \
  --project photo.Infrastructure/photo.Infrastructure.csproj \
  --startup-project photo.Api/photo.Api.csproj

dotnet ef database update \
  --project photo.Infrastructure/photo.Infrastructure.csproj \
  --startup-project photo.Api/photo.Api.csproj
```

## Auto-migration behaviour

| Environment | Behaviour |
|---|---|
| Development | `MigrateAsync()` called in `Program.cs` on startup |
| Testcontainers (CI) | `MigrateAsync()` called in `PhotoApiFactory.InitializeAsync()` |
| Production | Must be applied explicitly — intentionally NOT auto-applied |

## Baseline migration: `InitialSchema` (20260528023344)

Creates all tables from `docs/data-model.md`:

- Identity: `app_user`
- Taxonomy: `taxonomy_node`, `taxonomy_reparent_proposal`
- Groups: `photo_group` (TPH — all states in one table), `group_taxonomy`

No seed data. `group_status` and `proposal_status` lookup tables were removed — valid states are implied by the CLR type hierarchy. See [[Domain Rules]].

## Required packages

| Project | Package |
|---|---|
| `photo.Infrastructure` | `Microsoft.EntityFrameworkCore.Design` (for CLI tooling) |
| `photo.Api` | `Microsoft.EntityFrameworkCore.Design` (startup project for CLI) |

## Notes

- `__EFMigrationsHistory` provides idempotency — migrations only run once
- Hand-editing generated migration files is allowed only for constructs EF Core cannot express (partial indexes, triggers) — document any such edits with an inline comment

## Related

[[Domain Entities]] | [[Taxonomy Vertical]] | [[Groups Vertical]]
