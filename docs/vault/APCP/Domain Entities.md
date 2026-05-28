# Domain Entities

## Folder structure

Domain types live in `photo.Domain/Features/<Context>/` — vertical slices, not flat layers.

```
photo.Domain/Features/
  Identity/         AppUser, MemberId, Alias
  Taxonomy/         TaxonomyNode, ReparentProposal hierarchy, TaxonomyNodeId, Slug, TaxonomyPath, ProposalId
  Groups/           Group hierarchy, GroupId, GroupName, GroupTaxonomy, GroupTaxonomyId, MemberThreshold, DormancyDuration
  Shared/           UtcTimestamp, BlobId, CritiqueScore, PostId, CritiqueId, EventId, ShootInviteId
```

EF Core configurations mirror this under `photo.Infrastructure/Features/<Context>/`.

---

## Typed IDs

| Typed ID | Wraps | Context |
|---|---|---|
| `MemberId` | `Guid` | Identity — app_user PK |
| `TaxonomyNodeId` | `Guid` | Taxonomy — taxonomy_node PK |
| `ProposalId` | `Guid` | Taxonomy — taxonomy_reparent_proposal PK |
| `GroupId` | `Guid` | Groups — photo_group PK |
| `GroupTaxonomyId` | `Guid` | Groups — group_taxonomy PK |
| `PostId`, `CritiqueId`, `EventId`, `ShootInviteId` | `Guid` | Shared — future verticals |

---

## Entities

### Identity

**AppUser** (`app_user`) — minimal user record, referenced by all other entities via `MemberId CreatedBy`.  
Properties: `MemberId Id`, `string Email`, `Alias DisplayName`, `UtcTimestamp CreatedAt`

### Taxonomy

**TaxonomyNode** (`taxonomy_node`) — immutable identity (`id`, `name`, `slug`); `parent_id` and `path` change only via an approved reparent proposal.  
Factory: `CreateRoot(…)`, `CreateChild(…)` · Mutation: `Reparent(newParentId, newPath)`

**ReparentProposal** (`taxonomy_reparent_proposal`) — type hierarchy:

| Class | Terminal? | Transition methods |
|---|---|---|
| `PendingReparentProposal` | No | `Approve(…)` → `ApprovedReparentProposal`, `Reject(…)` → `RejectedReparentProposal` |
| `ApprovedReparentProposal` | Yes | — |
| `RejectedReparentProposal` | Yes | — |

Factory: `PendingReparentProposal.Create(…)`

### Groups

**Group** (`photo_group`) — type hierarchy (TPH, discriminator = `status_code`):

| Class | State | Terminal? | Transition methods |
|---|---|---|---|
| `ActiveGroup` | `active` | No | `MarkDormant(DateOnly)` → `DormantGroup` |
| `DormantGroup` | `dormant` | No | `Reactivate()` → `ActiveGroup`, `Archive(…)` → `ArchivedGroup` |
| `ArchivedGroup` | `archived` | Yes | — |

Factory: `ActiveGroup.Create(GroupName, MemberId, UtcTimestamp, MemberThreshold?)`

`DormantGroup.DormantSince: DateOnly` — always set (not nullable; lives only on this type).  
`ArchivedGroup` carries `DormantSince` from dormancy + `ArchivedBy: MemberId` + `ArchivedAt: UtcTimestamp`.

**GroupTaxonomy** (`group_taxonomy`) — join entity: one Group → many TaxonomyNodes. Links persist after archiving. Unique on `(group_id, taxonomy_node_id)`.  
Factory: `GroupTaxonomy.Create(GroupId, TaxonomyNodeId, MemberId, UtcTimestamp)`

---

## What was removed

`GroupStatus` and `ProposalStatus` lookup entities (and their `group_status` / `proposal_status` DB tables) were removed. The valid status codes are implied by the CLR type; no lookup table is needed. See [[Domain Rules]] for why.

---

## EF Core notes

- TPH discriminators: string literals in configuration, not constants from a lookup entity
- `HasDefaultValue(n)` fails with value-object converters → use `HasDefaultValueSql("n")`
- `WithMany(g => g.TaxonomyLinks)` must name the inverse collection or EF Core creates two relationships

## Related

[[Domain Rules]] | [[EF Core Migrations Infrastructure]] | [[Taxonomy Vertical]] | [[Groups Vertical]] | [[Identity Vertical]]
