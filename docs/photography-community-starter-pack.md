# Photography Community Platform — Requirements Discovery Brief

## Purpose of This Document

This is a structured briefing to seed a requirements discovery session for a web-based photography community platform. The goal is to grill the founder on specifics to surface real requirements, assumptions, gaps, and technical decisions. Do not let vague answers pass — push for concrete decisions on each area.

---

## What We Know So Far

### Concept
A web-based platform for small, local photography communities — modelled on the old Australian Photography Forum (APF) but modernised. The core differentiator is **human-first community** (local groups, meetups, real relationships) supported by **AI-assisted critique and editing advice**, rather than a global, impersonal critique service.

### Founder Profile
- Senior developer — will build this themselves
- Former APF member, community-grown photographer
- Specialises in wildlife, landscape, and birding photography (non-commercial genres)
- Australian market, starting local (likely Brisbane)
- Lifestyle business intent — not a VC-scale play

### Core Value Proposition
- Small regional/interest groups (not global noise)
- Persistent, structured place to share work (not lost in a Facebook feed)
- AI-assisted critique as a tool for members (especially entry-level)
- Meetup coordination as a first-class feature
- Community culture modelled on old-school photography forums

### What This Is NOT
- Not a global critique marketplace
- Not an editing-as-a-service outsourcing play
- Not a photography tutorial platform
- Not a gear/review site

---

## Areas to Grill the Founder On

### 1. Groups & Community Structure

- How are groups defined — by geography (suburb, city, state), by genre (wildlife, portrait, street), or both?
- Can a member belong to multiple groups?
- Who creates a group — anyone, or invite-only/admin-approved?
- What's the minimum viable group size before it feels alive? How do you handle cold-start for new groups?
- Is there a hierarchy — e.g., national > state > local?
- Should groups be public (browsable) or private (invite only)?
- Who moderates groups, and what powers do they have?

### 2. Photo Sharing & Critique

- What photo formats and sizes will be supported? What are the storage implications?
- Is each photo a standalone post, or are posts grouped (projects, series, albums)?
- What metadata matters — EXIF display, gear used, shooting conditions?
- How does critique work — free text comments, structured ratings, or both?
- Are there critique categories (composition, exposure, post-processing, subject)?
- Should critique be public to all group members, or private between poster and reviewer?
- Is there a "request critique" flag vs just sharing for appreciation?
- How do you prevent pile-on negativity that kills beginners? Is there a moderation layer?

### 3. AI Critique & Editing Advice

- What AI model(s) are you planning to use? (Claude, GPT-4o Vision, Gemini?)
- Is AI critique triggered automatically on upload, or on user request?
- What's the output format — free text, structured feedback, annotated image overlays?
- What's the scope of AI advice — technical only (exposure, focus, composition), or post-processing suggestions too?
- Do you want AI to reference specific tools (e.g., "in Lightroom, adjust X")?
- Is AI critique visible to the whole group, or private to the photographer?
- How do you handle AI being wrong or offensive? Is there a feedback/flag mechanism?
- What's your fallback if AI API costs become significant at scale?

### 4. Meetups & Events

- What does a meetup entry look like — location, date, description, RSVP, photo walk route?
- Is there a distinction between formal club events and informal "anyone want to shoot at X this weekend" posts?
- Do you want map integration for meetup locations or photo walk routes?
- RSVP only, or ticketed/paid events too?
- Post-meetup — is there a gallery or thread for photos from the event?
- How do you handle online-only events (critiques, webinars)?

### 5. User Roles & Permissions

- What roles exist? (e.g., member, group admin, site admin, guest/lurker)
- Can non-members view content, or is everything behind login?
- Is there a distinction between free and paid membership tiers?
- What does a guest see vs a logged-in member?
- Can a user be an admin in one group but a regular member in another?

### 6. Monetisation

- Free, freemium, or paid-only?
- If freemium — what's behind the paywall? (AI critique quota, storage, group creation?)
- Pricing model — monthly subscription, annual, one-time?
- Per-user or per-group pricing?
- Are group admins/organisers compensated, or is it volunteer-run?
- Do you want to support sponsored content, workshops, or affiliate gear links at any point?

### 7. Content & Storage

- Who owns uploaded photos — the user retains full rights?
- What's the storage strategy — self-hosted, S3/Cloudflare R2, CDN?
- Image compression/resizing pipeline — do you want to store originals, web-optimised, or both?
- What's the data retention policy for inactive accounts or deleted groups?
- Is there a watermarking or download-prevention feature for shared photos?

### 8. Technical Decisions

- Preferred tech stack? (Frontend framework, backend language, DB)
- Self-hosted or cloud-hosted? (AWS, GCP, Render, fly.io?)
- Auth strategy — self-managed, Auth0, Clerk, social login?
- Is this a monolith first, or microservices from day one?
- What's the MVP boundary — what's in v1 vs post-launch?
- Discourse as a base, or fully custom build?
- Mobile — responsive web only, or native app eventually?
- Any accessibility requirements?

### 9. Launch & Growth Strategy

- Where does the first group come from — do you personally seed it in Brisbane?
- How do you recruit the first 20–30 members?
- Are you reaching out to existing local photography clubs?
- What's the success metric at 6 months? At 12 months?
- How do you expand to a second city — same model, different person leads it?
- Are you comfortable being the face of the platform publicly?

### 10. Risk & Edge Cases

- What happens when a group goes quiet — archive, dissolve, merge?
- How do you handle copyright disputes over posted images?
- What's the abuse/harassment policy, and who enforces it?
- GDPR/Australian Privacy Act compliance — what personal data are you storing?
- How do you handle AI critique of photos that contain people's faces?
- What if a large group tries to migrate en masse to your platform and overwhelms infrastructure?

---

## Suggested Session Flow

1. Start with **Groups & Community Structure** — this defines the data model and almost everything else flows from it.
2. Move to **Photo Sharing & Critique** — the core content loop.
3. Cover **AI Critique** — this is the key technical differentiator, get specifics.
4. Cover **Meetups** — simpler but important culturally.
5. Defer **Monetisation** and **Launch Strategy** to later — but don't skip them entirely.
6. Close with **MVP boundary** — force a clear line between v1 and future.

---

## Red Flags to Watch For

- Vague answers on the MVP boundary — scope creep kills solo builds
- "I'll figure out monetisation later" — unit economics matter even for a lifestyle business
- Underestimating storage costs — photo platforms eat storage fast
- Assuming AI critique quality is good enough without testing it on actual beginner wildlife/birding photos
- Building groups before having a cold-start plan for each one

---

*Generated from initial concept discussion. Use this to drive a structured requirements session before any architecture or wireframing begins.*
