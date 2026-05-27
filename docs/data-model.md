# Data Model

## Overview

Two distinct layers:

- **Taxonomy** — permanent structural hierarchy. Nodes cannot be edited or deleted and are never merged. Defines feed roll-up regardless of Group state.
- **Groups** — community layer. Each Group has a unique UUID and is linked to one or more Taxonomy Nodes via a join table. Many Groups can be concurrently active on the same node. Groups also accumulate over time — archived Groups remain linked to their nodes permanently.

---

## Concrete Examples

### Taxonomy Trees

Two independent axes. A Group can be linked to nodes from either or both.

```
GEOGRAPHIC                          SUBJECT MATTER
──────────────────────────────      ──────────────────────
Australia                           Birds
└── Queensland                      ├── Waterbirds
│   ├── SE Qld                      └── Raptors
│   │   ├── Ipswich                 Wildlife
│   │   ├── Gold Coast              ├── Reptiles
│   │   └── Sunshine Coast          └── Mammals
│   └── North Qld                   Landscape
│       └── Cairns                  ├── Seascape
└── New South Wales                 └── Outback
    ├── Sydney                      Macro
    └── Blue Mountains              Street Photography
```

### Groups and Their Taxonomy Links

Each row is one Group (one UUID). Taxonomy links are rows in `group_taxonomy`.

| Group | Status | Linked Taxonomy Nodes |
|---|---|---|
| Ipswich Photography Club | active | Ipswich |
| Ipswich Bird Photographers | active | Ipswich · Birds |
| Gold Coast Photographers | active | Gold Coast |
| Gold Coast Wildlife Collective | active | Gold Coast · Wildlife |
| Gold Coast Street Shooters | active | Gold Coast · Street Photography |
| SEQ Bird Watchers | active | SE Qld · Birds |
| SEQ Waterbird Watch | active | SE Qld · Waterbirds |
| Cairns Wildlife Photography | active | Cairns · Wildlife |
| Queensland Macro Society | active | Queensland · Macro |
| Australian Landscape Photographers | active | Australia · Landscape |

Key observations:
- **Gold Coast** has three concurrent active Groups — all valid, each with its own UUID.
- **Ipswich** has two concurrent active Groups — one geographic-only, one spanning geographic + subject.
- **SEQ Bird Watchers** and **SEQ Waterbird Watch** are both linked to SE Qld; one also links into the Birds subject tree, the other into the Waterbirds sub-node.
- **Sunshine Coast** has no active Group — it still exists in the taxonomy and its (empty) content rolls up through SE Qld to Queensland.

### Feed Roll-up for a Gold Coast Member

A post in "Gold Coast Photographers" rolls up through:

```
Gold Coast → SE Qld → Queensland → Australia
```

A post in "Gold Coast Wildlife Collective" rolls up through:

```
Gold Coast → SE Qld → Queensland → Australia
Wildlife   → (root)
```

Roll-up follows all taxonomy links for that Group. The Group's content appears in the feed of every ancestor node across all linked trees.

---

## Entity Relationship

```
taxonomy_node                 group_taxonomy              photo_group
─────────────────────         ──────────────────          ──────────────────────
id           PK        1 ─── taxonomy_node_id FK          id            PK
parent_id    FK (self)        group_id         FK ─── 1   name
name                          created_at                  status_code   FK → group_status
slug                          created_by FK               member_threshold
path                                                       dormant_since
sort_order                    UNIQUE(group_id,             archived_at
created_at                      taxonomy_node_id)          archived_by   FK → app_user
created_by                                                 created_at
                                                           created_by    FK → app_user
     │
     │ 1
     ▼ 0..many
taxonomy_reparent_proposal                   group_status (lookup)
──────────────────────────────               ─────────────────────
id                  PK                       code        PK
node_id             FK → taxonomy_node       label
current_parent_id   FK → taxonomy_node       description
proposed_parent_id  FK → taxonomy_node       sort_order
reason
proposed_by         FK → app_user            proposal_status (lookup)
proposed_at                                  ───────────────────────
status_code         FK → proposal_status     code        PK
reviewed_by         FK → app_user            label
reviewed_at                                  sort_order
review_notes
```

---

## Group Lifecycle

```
              [created]
                  │
                  ▼
              ACTIVE  ◄────────────────────────────────┐
              (≥ threshold)                            │ re-activated
                  │                                    │ (new Group Admin)
                  │ below threshold for 90 days        │
                  ▼                                    │
            DORMANT ───────────────────────────────────┘
            (feed continues to roll up)
                  │
                  │ Site Admin decision
                  ▼
           ARCHIVED  (terminal — read-only, node links and content preserved)
```

---

## Schema

### Lookup Tables

```sql
CREATE TABLE group_status (
  code        text PRIMARY KEY,
  label       text NOT NULL,
  description text,
  sort_order  int  NOT NULL DEFAULT 0
);

INSERT INTO group_status (code, label, description, sort_order) VALUES
  ('active',   'Active',   'At or above member threshold, operating normally', 1),
  ('dormant',  'Dormant',  'Below threshold for 90 days, feed rolls up',       2),
  ('archived', 'Archived', 'Read-only, no new activity permitted',             3);


CREATE TABLE proposal_status (
  code        text PRIMARY KEY,
  label       text NOT NULL,
  sort_order  int  NOT NULL DEFAULT 0
);

INSERT INTO proposal_status (code, label, sort_order) VALUES
  ('pending',  'Pending Review', 1),
  ('approved', 'Approved',       2),
  ('rejected', 'Rejected',       3);
```

### Taxonomy Layer

```sql
-- Nodes are immutable once created: id, name, slug never change and nodes are never deleted.
-- parent_id and path may change only via an approved reparent proposal.
CREATE TABLE taxonomy_node (
  id          uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
  parent_id   uuid        REFERENCES taxonomy_node(id) ON DELETE RESTRICT,
  name        text        NOT NULL,
  slug        text        NOT NULL UNIQUE,
  path        text        NOT NULL,  -- materialised: '/aus/qld/se-qld/ipswich'
  sort_order  int         NOT NULL DEFAULT 0,
  created_at  timestamptz NOT NULL DEFAULT now(),
  created_by  uuid        NOT NULL REFERENCES app_user(id)
);

CREATE INDEX idx_taxonomy_node_path   ON taxonomy_node USING btree (path);
CREATE INDEX idx_taxonomy_node_parent ON taxonomy_node (parent_id);


-- Re-parent proposals: Group Admin proposes, Site Admin approves.
-- On approval, parent_id and path are updated. id, name, slug are never touched.
CREATE TABLE taxonomy_reparent_proposal (
  id                 uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
  node_id            uuid        NOT NULL REFERENCES taxonomy_node(id),
  current_parent_id  uuid        REFERENCES taxonomy_node(id),
  proposed_parent_id uuid        NOT NULL REFERENCES taxonomy_node(id),
  reason             text,
  proposed_by        uuid        NOT NULL REFERENCES app_user(id),
  proposed_at        timestamptz NOT NULL DEFAULT now(),
  status_code        text        NOT NULL REFERENCES proposal_status(code) DEFAULT 'pending',
  reviewed_by        uuid        REFERENCES app_user(id),
  reviewed_at        timestamptz,
  review_notes       text
);
```

### Group Layer

```sql
-- Each Group has a unique UUID independent of its taxonomy links.
CREATE TABLE photo_group (
  id               uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
  name             text        NOT NULL,
  status_code      text        NOT NULL REFERENCES group_status(code) DEFAULT 'active',
  member_threshold int         NOT NULL DEFAULT 15,
  dormant_since    date,
  archived_at      timestamptz,
  archived_by      uuid        REFERENCES app_user(id),
  created_at       timestamptz NOT NULL DEFAULT now(),
  created_by       uuid        NOT NULL REFERENCES app_user(id)
);

CREATE INDEX idx_photo_group_status ON photo_group (status_code);


-- A Group may be linked to many taxonomy nodes.
-- A taxonomy node may have many Groups concurrently and accumulates them over time.
-- Archived group links are preserved — they are never removed.
CREATE TABLE group_taxonomy (
  id               uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
  group_id         uuid        NOT NULL REFERENCES photo_group(id) ON DELETE CASCADE,
  taxonomy_node_id uuid        NOT NULL REFERENCES taxonomy_node(id) ON DELETE RESTRICT,
  created_at       timestamptz NOT NULL DEFAULT now(),
  created_by       uuid        NOT NULL REFERENCES app_user(id),

  UNIQUE (group_id, taxonomy_node_id)
);

CREATE INDEX idx_group_taxonomy_node  ON group_taxonomy (taxonomy_node_id);
CREATE INDEX idx_group_taxonomy_group ON group_taxonomy (group_id);
```

---

## Feed Roll-up

Roll-up traverses the taxonomy tree via `path`, not Group state. A node with no active Group is transparent — its children's content passes through to its parent unchanged.

```sql
-- All ancestor node ids for a given node (used for feed aggregation)
SELECT id
FROM   taxonomy_node
WHERE  '/aus/qld/se-qld/ipswich' LIKE (path || '%')
   AND id != '<ipswich-node-id>';
```

A Group's content rolls up through every ancestor of every node it is linked to. "Gold Coast Wildlife Collective" (linked to Gold Coast + Wildlife) rolls up through both trees independently.

---

## Constraints Summary

| Rule | Enforced by |
|---|---|
| Taxonomy node identity never changes | Application layer guard + DB triggers on `id`, `name`, `slug` |
| Taxonomy node cannot be deleted | `ON DELETE RESTRICT` on all FKs referencing `taxonomy_node` |
| Taxonomy nodes are never merged | Policy — no merge operation exists |
| Many Groups can be active on the same node concurrently | No constraint — this is intentional and expected |
| Same Group cannot be linked to the same node twice | `UNIQUE (group_id, taxonomy_node_id)` on `group_taxonomy` |
| Group links persist after archiving | No cascade delete on `group_taxonomy` when Group is archived |
| Group status values are extensible | Lookup table `group_status`, not an enum |
| Re-parent requires Site Admin approval | `taxonomy_reparent_proposal` workflow; path updated only on approval |
