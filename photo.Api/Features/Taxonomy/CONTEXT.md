# Taxonomy

Manages the permanent, immutable node hierarchy across two independent trees — geographic and subject matter. The Taxonomy defines feed roll-up paths independently of Group lifecycle. Nodes are never deleted, renamed, or merged.

## Language

**Taxonomy**:
The permanent hierarchy of Nodes across two independent trees: **geographic** (Australia → Queensland → SE Qld → Ipswich) and **subject matter** (Wildlife → Mammals). Defines Feed Roll-up regardless of Group lifecycle state.
_Avoid_: Category tree, tag hierarchy, topic tree

**Node**:
A single entry in the Taxonomy tree. Prefer "Group" in product and UI language; use "Node" only when discussing the structural hierarchy.
_Avoid_: Category, tag, topic (in the structural sense)

**Parent Node**:
The next Node up the Taxonomy from a given Node (e.g. SE Qld is the parent of Ipswich). Ancestry is structural — it does not confer social Membership on ancestor Groups.
_Avoid_: Super-group, umbrella group, ancestor group

**Feed Roll-up**:
The automatic aggregation of content from child Nodes up through their ancestors. A Post in "Gold Coast Photography" appears in the feeds of SE Qld, Queensland, and Australia without any action by the poster. Follows the Taxonomy path, not Group lifecycle — a Node with no active Group passes its children's content upward transparently.
_Avoid_: Feed aggregation, content inheritance, parent feed

**Reparent Proposal**:
A formal request to move a Taxonomy Node to a different Parent Node. Proposed by a Group Admin, approved or rejected by the Site Admin. On approval, the Node's `parent_id` and `path` are updated. The Node's `id`, `name`, and `slug` never change.
_Avoid_: Node move, taxonomy edit, restructure request
