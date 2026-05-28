# Taxonomy Vertical

**Context document**: `photo.Api/Features/Taxonomy/CONTEXT.md`
**Feature slice**: `photo.Api/Features/Taxonomy/`
**Database tables**: `taxonomy_node`, `taxonomy_reparent_proposal`, `group_taxonomy`

Manages the permanent, immutable node hierarchy across two independent trees — geographic and subject matter. Taxonomy is structural and never changes identity; Groups are operational and have a lifecycle.

## Two independent trees

- **Geographic**: Australia → Queensland → SE Qld → Ipswich
- **Subject matter**: Wildlife → Mammals

A Group can link to one Node per tree (one geographic, one subject-matter, or both) via the `group_taxonomy` join table. Multiple Groups can be active on the same Node concurrently.

## Immutability rules

- `id`, `name`, and `slug` on a Node **never change** after creation
- Nodes are **never deleted or merged**
- `parent_id` and `path` may change only via an approved `taxonomy_reparent_proposal`
- Design and seed the initial taxonomy carefully — corrections require the reparent workflow

## Materialised path

`taxonomy_node.path` stores the full ancestry string (e.g. `/aus/qld/se-qld/ipswich`). Feed Roll-up uses `path` prefix queries — no recursive CTE needed.

## Feed Roll-up

A Post in any Group linked to "Ipswich" appears in feeds for SE Qld, Queensland, and Australia automatically. Roll-up follows the Taxonomy path, not Group lifecycle state — a Node with no active Group still passes children's content upward transparently.

## Reparent Proposal workflow

```
PENDING → APPROVED  (Site Admin approves → parent_id and path updated)
PENDING → REJECTED  (Site Admin rejects → no change)
```

Proposed by Group Admin. Only Site Admin can approve or reject.

## Module interface (from PRD)

```csharp
GetAncestors(nodeId)
ProposeReparent(nodeId, newParentId, proposedBy)
ApproveReparent(proposalId)
```

## Test priorities

- Ancestor path queries return correct roll-up nodes for a given path
- Reparent proposal lifecycle: pending → approved → path updated; pending → rejected → path unchanged
- Immutability guards: assert `id`, `name`, `slug` cannot be changed after creation

## Entity classes (issue #3)

- `TaxonomyNode` — `photo.Domain/Entities/TaxonomyNode.cs`; configured in `TaxonomyNodeConfiguration`
- `TaxonomyReparentProposal` — `photo.Domain/Entities/TaxonomyReparentProposal.cs`; configured in `TaxonomyReparentProposalConfiguration`
- Typed IDs: `TaxonomyNodeId`, `ProposalId`
- Value objects mapped via EF converters: `Slug`, `TaxonomyPath`

## Related

[[Verticals Index]] | [[Groups Vertical]] | [[Posts Vertical]] | [[Domain Entities]] | [[EF Core Migrations Infrastructure]]
