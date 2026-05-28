# Groups

Manages the operational lifecycle of Groups and Member participation. The Taxonomy is structural and permanent; Groups are operational and transition through lifecycle states. A Group is the primary unit of Membership and content on the platform.

## Language

**Group**:
A community node linked to the Taxonomy, defined by geography (e.g. Ipswich, SE Qld) or subject matter (e.g. Wildlife, Birds). The primary unit of Membership and content. A Group can be linked to one Node from the geographic tree, one from the subject-matter tree, or both. Multiple Groups can be active on the same Node concurrently.
_Avoid_: Club, channel, community, forum

**Membership**:
An explicit act of joining a Group. A Member who joins appears in the Group's member list and receives notifications. Distinct from Feed Roll-up, which is automatic and invisible.
_Avoid_: Subscription, follow, enrollment

**Threshold**:
The member count at which a Group is considered self-sustaining. Configurable per Group (default: 15). When a Group falls below Threshold for 90 consecutive days it transitions to Dormant. Rising back above Threshold resets the Dormant timer.
_Avoid_: Quorum, minimum size, viability count

**Group Lifecycle**:
The operational states of a Group: **Active** → **Dormant** → **Archived**. Active: at or above Threshold. Dormant: below Threshold for 90 days — Feed Roll-up continues, content is visible, no new Posts. Archived: terminal, read-only, Site Admin decision. Taxonomy Node links and all content are preserved after archiving.
_Avoid_: Group status, group state (as a general term — use the specific state names)

⚠️ **Open design question**: Archiving an intermediate Taxonomy Node (e.g. SE Qld) while child Groups remain active has unresolved consequences for Feed Roll-up and child Group visibility. Must be decided in a dedicated design session before implementing Group archiving for non-leaf nodes.
