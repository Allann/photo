# ADR-0011: Paid Tier Members can start their own Groups

**Status:** Decided  
**Date:** 2026-09-30

A Paid Tier Member can start a Group directly, without Site Admin approval. They choose its name and one or more existing Taxonomy Nodes, join it, and are appointed its Group Admin in the same step. The Group starts Active with the default Threshold, so one that never attracts enough Members goes Dormant through the normal lifecycle and the Site Admin can archive it. Free Tier Members cannot start Groups. Taxonomy Nodes stay Site Admin–only: a founder places the Group in the existing tree and does not extend it.

We chose this so communities can form without waiting on the Site Admin, while keeping ADR-0010 intact: the founder becomes a Group Admin, and Group Admins must hold the Paid Tier.

## Considered Options

- **Site Admin only (the original PRD story 10)** — rejected: the Site Admin becomes a bottleneck for every new community.
- **Member requests, Site Admin approves** — rejected for now: it still routes every Group through the Site Admin; the Threshold and Dormant lifecycle already clean up Groups that do not take off.
- **Any Member starts a Group** — rejected: the founder would be a Group Admin without the Paid Tier, contradicting ADR-0010.

## Consequences

- The Site Admin still creates Groups (with a custom Threshold) and remains the only role that creates Taxonomy Nodes, renames or links Groups, and archives Groups.
- A founder whose Paid Tier lapses loses the Group Admin role like any other (ADR-0010); the Group then shows as unmoderated in the Site Admin's list.
- Until billing exists (ADR-0005), a Member needs the Site Admin to grant the Paid Tier before they can start a Group.
