# Identity Vertical

**Context document**: `photo.Api/Features/Identity/CONTEXT.md`
**Feature slice**: `photo.Api/Features/Identity/`
**Database tables**: `app_user`, `group_admin`

Covers member registration, public identity, platform roles, and account lifecycle including Australian Privacy Act compliance.

## Roles

Three roles — no others:

| Role | Scope | Appointed by |
|---|---|---|
| Member | Default on registration | Self (registration) |
| Group Admin | Per (member, group) pair | Site Admin only |
| Site Admin | Platform-wide | N/A (founder initially) |

Group Admin powers are strictly scoped to one Group — no cross-group elevation. Stored as `group_admin(member_id, group_id)`.

## Key invariants

- An Alias is the public identity everywhere: Posts, Critiques, watermarks, gallery URLs
- Group Admin appointment is per-Group — the same member can be Group Admin in multiple Groups as separate rows
- Site Admin is the only role that can create Groups, create Taxonomy Nodes, appoint Group Admins, and archive Groups

## Account lifecycle

- Registration: email + alias → Member role
- Profile update: alias, Editing Software Preference
- Account Deletion: hard delete of `app_user` and all PII; Posts optionally retained anonymised

## Privacy compliance (Australian Privacy Act 1988)

- Account Deletion must be built in from day one — not a post-launch addition
- Data export (copy of all personal data held) must be available on request
- Privacy policy must be published before the platform accepts registrations

## Auth

Keycloak (OIDC/JWT) with `Keycloak.AuthServices.Authentication` in the API. Local development orchestration is handled by Aspire AppHost; endpoint authorization is enforced at route-group level (`RequireAuthorization`) and middleware (`UseAuthentication`/`UseAuthorization`).

## Deferred

- Paid Tier billing (Stripe or equivalent billing integration)
- Editing Software Preference is stored in v1 but only consumed by AI Critique (post-launch)

## Related

[[Verticals Index]] | [[Groups Vertical]] | [[Critique Vertical]]
