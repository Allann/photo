# Groups Vertical

**Context document**: `photo.Api/Features/Groups/CONTEXT.md`
**Feature slice**: `photo.Api/Features/Groups/`
**Database tables**: `photo_group`, `group_membership`, `group_admin`, `group_taxonomy`, `group_status` (lookup)

Manages the operational lifecycle of Groups and Member participation. The Taxonomy is structural and permanent; Groups are operational and transition through lifecycle states.

## Group Lifecycle state machine

```
ACTIVE ──(below Threshold for 90 days)──→ DORMANT
DORMANT ──(above Threshold again)──────→ ACTIVE   (timer resets)
DORMANT ──(Site Admin decision)────────→ ARCHIVED  (terminal)
```

- **ACTIVE**: at or above Threshold, accepting new Posts
- **DORMANT**: below Threshold for 90 consecutive days — Feed Roll-up continues, content visible, no new Posts
- **ARCHIVED**: read-only, content preserved, Taxonomy Node links preserved

## Threshold

Default: 15 members. Configurable per Group — early Groups should be given more time. When membership rebounds above Threshold, the Dormant timer resets (Group returns to ACTIVE).

## Taxonomy linkage

`group_taxonomy(group_id, taxonomy_node_id)` — a Group can link to one geographic Node and one subject-matter Node. Multiple Groups on the same Node are allowed and not constrained.

## Group Admin appointment

Stored as `group_admin(member_id, group_id)`. Powers scoped strictly to the linked Group. Site Admin is the only actor who can create Groups and appoint Group Admins.

## Cold-start risk

The platform launches with the founder seeding an initial Group in Brisbane. Threshold is configurable per Group to give early Groups more time to reach self-sustaining membership.

## Open design question

Archiving an intermediate Taxonomy Node (e.g. SE Qld) while child Groups remain active has unresolved consequences for Feed Roll-up and child Group visibility. **Do not implement Group archiving for non-leaf nodes until this is resolved.**

## Test priorities

- State machine transitions: ACTIVE → DORMANT at day 90, DORMANT → ARCHIVED on Site Admin action
- Threshold mechanic: Dormant timer resets on membership rebound above Threshold
- Feed Roll-up continues correctly when Group is DORMANT

## Entity classes (issue #3)

- `PhotoGroup` — `photo.Domain/Entities/PhotoGroup.cs`; configured in `PhotoGroupConfiguration`
- `GroupTaxonomy` — `photo.Domain/Entities/GroupTaxonomy.cs`; configured in `GroupTaxonomyConfiguration`
- `GroupStatus` — lookup entity seeded at migration time; codes as static constants on class
- Typed IDs: `GroupId`, `GroupTaxonomyId`

## Related

[[Verticals Index]] | [[Taxonomy Vertical]] | [[Identity Vertical]] | [[Posts Vertical]] | [[Events Vertical]] | [[Domain Entities]] | [[EF Core Migrations Infrastructure]]
