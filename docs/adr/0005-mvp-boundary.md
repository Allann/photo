# v1 ships community and human critique only; AI, billing, and advanced features are post-launch

_Amended 2026-09-27: Paid Tier entitlements (not billing) moved into v1; Works, Exhibiting, and Desktop sharing added._

Scope creep is the primary risk for a solo-built lifestyle platform. The v1 boundary is drawn to validate the core community loop — groups, posting, human critique, and meetups — before adding the paid layer or complex infrastructure.

## In scope for v1

- Group taxonomy (geography + genre, admin-seeded)
- Membership, feed roll-up, and automatic threshold mechanic
- Photo posts with EXIF extraction, owner approval, and visible watermarking
- Appreciation and human critique (Technical + Subjective scoring)
- Member gallery (system-generated URL, login required for full resolution) with Works, Versions, and Exhibiting; Free Tier limited to 10 Exhibited Works from launch
- Paid Tier entitlements (unlimited Exhibited Works, Series), granted manually by the Site Admin — no billing
- Talovyn Desktop sharing to Community (free for all Members, JPG only — see ADR-0009)
- Basic Events and Shoot Invites

## Deferred post-launch

- AI Critique (requires inference infrastructure and quality validation)
- Billing (Stripe integration, subscription management) — Paid Tier status exists in v1 but is not purchasable
- Custom gallery URL (vanity URLs for paid members)
- C2PA / Content Credentials embedding (invisible watermarking)
- Thematic Galleries (cross-group tag aggregation)
- Post-event photo galleries

## Consequences

- Launch without monetisation — no billing until the community loop is validated, but the Free Tier limit and Paid Tier entitlements apply from day one so no Member loses anything when billing arrives
- AI inference infrastructure (Azure Container Apps GPU) is not needed at launch
- Billing and subscription management (Clerk + Stripe) deferred entirely
