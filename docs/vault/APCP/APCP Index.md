# APCP Index

Australian Community Photography Platform — master index for this vault.

## Foundation

- [[Verticals Index]] — all nine bounded contexts
- [[Tech Stack]] — .NET 10, Next.js, PostgreSQL, Azure, Aspire
- [[Domain Rules]] — value objects, state machines, aggregates, forbidden patterns
- [[Domain Entities]] — all entity classes, typed IDs, value-object mapping notes
- [[EF Core Migrations Infrastructure]] — migration tooling, auto-migration behaviour, CLI commands

## Cross-cutting concerns

- **Terminology**: `CONTEXT-MAP.md` at repo root → per-context `photo.Api/Features/<Context>/CONTEXT.md`
- **ADRs**: system-wide in `docs/adr/`; context-specific in `photo.Api/Features/<Context>/docs/adr/`
- **Privacy**: Australian Privacy Act 1988 — GPS/serial stripped at ingest, Account Deletion built-in from day one
- **Commerce**: permanently out of scope (ADR-0002)
- **Full-res images**: never served publicly under any circumstances — enforced at serving layer

## Related

[[Verticals Index]]
