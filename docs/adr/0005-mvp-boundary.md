# v1 ships community and human critique only; AI, billing, and advanced features are post-launch

Scope creep is the primary risk for a solo-built lifestyle platform. The v1 boundary is drawn to validate the core community loop — groups, posting, human critique, and meetups — before adding the paid layer or complex infrastructure.

## In scope for v1

- Group taxonomy (geography + genre, admin-seeded)
- Membership, feed roll-up, and automatic threshold mechanic
- Photo posts with EXIF extraction, owner approval, and visible watermarking
- Appreciation and human critique (Technical + Subjective scoring)
- Member gallery (system-generated URL, login required for full resolution)
- Basic Events and Shoot Invites

## Deferred post-launch

- AI Critique (requires inference infrastructure and quality validation)
- Paid tier and billing (Stripe integration, subscription management)
- Custom gallery URL (vanity URLs for paid members)
- C2PA / Content Credentials embedding (invisible watermarking)
- Thematic Galleries (cross-group tag aggregation)
- Post-event photo galleries

## Consequences

- Launch as free-only — no monetisation until the community loop is validated
- AI inference infrastructure (Azure Container Apps GPU) is not needed at launch
- Billing and subscription management (Clerk + Stripe) deferred entirely
