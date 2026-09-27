# ADR-0010: Group Admins must be Paid Tier Members

**Status:** Decided  
**Date:** 2026-09-27

A Group Admin must hold the Paid Tier. The role ends the moment the Member's Paid Tier lapses — the 30-day gallery grace period does not apply to it — and renewing does not restore it: only the Site Admin can re-appoint. While a Group has no Group Admin, the Site Admin moderates it, and such Groups are flagged in the Site Admin's Group list; a renewing former Group Admin is surfaced to the Site Admin with a one-step re-appoint.

We chose this over the usual "volunteer moderators are rewarded" model because moderation needs sight of every Post in the Group, including earlier Posts hidden from Free Tier Members once a Follow-up exists, and because a paid commitment is a stronger signal of an invested moderator than appointment alone. We accept a smaller pool of Group Admins in exchange.

## Considered Options

- **Grant moderation-only visibility to any Group Admin, regardless of tier** — rejected: it creates a second route to seeing Paid Tier progression content and weakens the commitment signal.
- **Restore the role automatically on renewal** — rejected: appointment is a deliberate Site Admin act, the Group may already have a replacement, and a lapse is a natural point to reconsider.

## Consequences

- Until billing exists (ADR-0005), every Group Admin appointment requires the Site Admin to grant the Paid Tier manually.
- A lapse leaves a Group without a Group Admin until the Site Admin acts; the Site Admin carries that moderation load.
