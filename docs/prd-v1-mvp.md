# PRD: Photography Community Platform — v1 MVP

## Problem Statement

Photography communities in Australia lack a structured, persistent home online. Existing options are either global and impersonal (Instagram, 500px), or informal and ephemeral (Facebook groups). The Australian Photography Forum — the model this platform is based on — provided a human-first community where local photographers could share work, give and receive genuine critique, and coordinate real-world meetups. That culture no longer has a home. Beginners in particular have no structured way to get craft feedback from peers in their own region; they post into a void and receive likes, not growth.

## Solution

A web-based platform for small, local photography communities, structured around geography and genre. Members join Groups, post photos, give and receive Appreciation and structured human Critique, and coordinate Events and Shoot Invites. Every member gets a persistent Member Gallery — a shareable home for their work that isn't lost in a feed. The platform is human-first: community and craft are the product, not engagement metrics.

v1 ships the core community loop only. AI Critique, paid tier billing, Custom Gallery URLs, Content Credentials, and Thematic Galleries are deferred post-launch.

## User Stories

### Onboarding & Identity

1. As a prospective member, I want to register with an email and alias, so that I can join the community without exposing my real name.
2. As a new member, I want to browse the Group taxonomy before signing up, so that I can see whether my local area or genre has an active Group.
3. As a new member, I want to set my Editing Software Preference on my profile, so that future AI Critique (post-launch) can give me tool-specific advice.
4. As a member, I want to update my alias and profile settings, so that my public identity reflects who I am now.
5. As a member, I want to delete my account, so that my personal data is removed from the platform in accordance with the Australian Privacy Act.

### Groups & Taxonomy

6. As a member, I want to browse the Group taxonomy by geography and genre, so that I can discover communities relevant to me.
7. As a member, I want to join one or more Groups, so that I can participate in those communities and have my posts appear in their feeds.
8. As a member, I want to leave a Group, so that I can manage my community involvement as my interests change.
9. As a Site Admin, I want to create taxonomy nodes (geography or genre), so that the hierarchy grows as new communities form.
10. As a Site Admin, I want to create Groups and link them to taxonomy nodes, so that members have organised communities to join.
11. As a Site Admin, I want to appoint Group Admins for specific Groups, so that trusted members can moderate without needing platform-level access.
12. As a Group Admin, I want to propose a reparent of a taxonomy node, so that the hierarchy can be corrected as communities grow and split.
13. As a Site Admin, I want to approve or reject reparent proposals, so that taxonomy changes are governed.
14. As a member, I want to see my Group's current status (active, dormant), so that I know whether the community is healthy.
15. As a Site Admin, I want to archive a dormant Group, so that inactive communities are preserved in read-only form without polluting active views.
16. As a member, I want a Group's content to remain visible after archiving, so that historical posts and critique are not lost.
17. As a member, I want my Group's posts to automatically roll up to ancestor Groups in the feed, so that regional and genre communities are aggregated without me having to manually follow each level.
18. As a member, I want to see that a Group has reached its threshold, so that I understand when a local community is considered self-sustaining.

### Photo Posts

19. As a member, I want to upload a JPG photo (up to 25MB) to a Group I belong to, so that I can share my work with that community.
20. As a member, I want the platform to automatically extract EXIF metadata (shutter speed, aperture, ISO, focal length, camera make/model, date shot) from my upload, so that technical context is displayed without manual entry.
21. As a member, I want GPS coordinates and device serial numbers stripped from my photo before storage, so that my location and equipment identity are not exposed.
22. As a member, I want to add Shooting Context to my Post, so that I can share conditions, intent, or equipment notes that EXIF doesn't capture.
23. As a member, I want to choose whether my photo is owner-approved for public visibility, so that I control whether it appears to non-members.
24. As a member, I want to flag my Post as open to Critique, so that reviewers know structured feedback is welcome.
25. As a member, I want to view my Post's EXIF data displayed on the Post page, so that others can learn from my settings.
26. As a member, I want to delete my own Post, so that I can manage my content.
27. As a Group Admin, I want to remove a Post from my Group, so that I can moderate content that violates community standards.

### Image Serving & Protection

28. As a guest (not logged in), I want to see owner-approved photos at thumbnail quality with a visible watermark, so that I can browse without a login while the photographer's work is protected.
29. As a logged-in member, I want to see photos at medium resolution with a visible watermark, so that I get a better viewing experience while photographer rights are still protected.
30. As a logged-in member viewing a Member Gallery, I want to see the owner's photos at full resolution, so that I can appreciate the work at its best.
31. As a member, I want my photos to always carry a visible watermark (my alias, site URL, and date) regardless of where they are viewed, so that my authorship is always attributed.
32. As a member, I want to know that the original quality of my uploaded photo is never served publicly, so that I can share work on the platform without fear of it being taken at full quality.

### Appreciation & Critique

33. As a member, I want to give Appreciation (a like) to any Post, so that I can acknowledge work without necessarily providing detailed feedback.
34. As a member, I want to see the Appreciation count on a Post, so that I can gauge community response.
35. As a member, I want to submit a Critique on a Post that has a Critique Request, so that I can give structured feedback to the photographer.
36. As a member, I want to score a Post on Technical criteria (Exposure, Focus & Sharpness, Depth of Field, Post-processing), so that craft-based feedback is objective and consistent.
37. As a member, I want to score a Post on Subjective criteria (Composition, Impact, Light, Storytelling / Subject), so that artistic feedback is captured separately from technical skill.
38. As a member, I want to add free-text to my Critique alongside scores, so that I can explain my ratings and offer specific suggestions.
39. As a post owner, I want to see all Critiques on my Post, so that I can learn from the feedback.
40. As a post owner, I want to see aggregate Critique scores on my Post, so that I get an overall picture of how my work is rated.
41. As a Group Admin, I want to remove a Critique that is abusive or off-topic, so that the community remains constructive.
42. As a Site Admin, I want to configure the Critique Criteria for the platform, so that the scoring dimensions can be adjusted as the community evolves.

### Events & Shoot Invites

43. As a Group Admin, I want to create an Event with a location, date/time, description, and RSVP, so that the Group has a formal activity in its calendar.
44. As a member, I want to RSVP to an Event, so that the Group Admin knows who is attending.
45. As a member, I want to view upcoming Events for my Groups, so that I can plan to attend.
46. As a Group Admin, I want to edit or cancel an Event, so that I can correct details or remove events that no longer proceed.
47. As a member, I want to create a Shoot Invite with a location, date, and a simple "coming?" response, so that I can informally organise a casual outing with fellow members.
48. As a member, I want to respond to a Shoot Invite, so that the organiser knows who might turn up.
49. As a member, I want to see active Shoot Invites in my Group, so that I can join unplanned outings.
50. As a member, I want Shoot Invites to be clearly distinct from formal Events, so that I understand the difference in commitment and organisation.

### Member Gallery

51. As a member, I want a Member Gallery that aggregates all my Posts across all Groups, so that I have a persistent, shareable home for my work.
52. As a member, I want to share my Member Gallery URL with people outside the platform, so that I can use it in place of a personal photography website.
53. As a guest viewing a Member Gallery, I want to see the owner's owner-approved photos at thumbnail quality, so that I get a preview of the gallery without logging in.
54. As a logged-in member viewing another member's gallery, I want to see photos at full resolution, so that the gallery shows work at its best.
55. As a member, I want my Member Gallery to display my EXIF metadata and Shooting Context alongside each Post, so that visitors can learn from my settings and approach.

### Moderation & Administration

56. As a Group Admin, I want to pin a Post in my Group, so that important content stays visible at the top.
57. As a Group Admin, I want to remove a member from my Group, so that I can act on community standard violations.
58. As a Site Admin, I want to override Group Admin actions across all Groups, so that platform-wide issues can be resolved.
59. As a Site Admin, I want to view a list of all Groups and their lifecycle status, so that I can monitor community health.
60. As a member, I want to report a Post or Critique as inappropriate, so that Group Admins and Site Admin are alerted.

### Privacy & Compliance

61. As a member, I want to request a copy of all personal data the platform holds about me, so that I can exercise my rights under the Australian Privacy Act.
62. As a member, I want to delete my account and have my personal data removed or anonymised, so that I can leave the platform cleanly.
63. As a member, I want assurance that my photos are not used to train AI models without my explicit opt-in, so that my intellectual property is respected.
64. As a visitor, I want to read a plain-language privacy policy before registering, so that I understand what data is collected and why.

---

## Implementation Decisions

### Technology Stack

- **Frontend:** Next.js (TypeScript) hosted on Azure Static Web Apps — mobile-first responsive, no native app in v1.
- **API:** ASP.NET Core (C#) hosted on Azure App Service or Container Apps.
- **Database:** PostgreSQL on Azure.
- **Image Storage:** Azure Blob Storage (Masters and Thumbnails only; originals discarded after ingest).
- **Image Processing:** Azure Container Apps (persistent, not serverless — required for watermarking pipeline).
- **Auth:** ASP.NET Core Identity + Clerk. Three roles: Member, Group Admin, Site Admin.

### Module Boundaries

**Image Ingest Module**
Accepts a JPG upload, rejects non-JPG and files over 25MB. Strips GPS coordinates and device serial EXIF fields. Resizes to Master (2400px longest edge, JPG 85%) and Thumbnail (800px longest edge, JPG 70%). Writes both to Azure Blob Storage. Discards the original upload. Interface: `IngestAsync(stream, ownerId) → (masterId, thumbnailId)`.

**Image Serving Module**
Handles all image delivery. Determines quality tier from the authenticated context: public (thumbnail), logged-in member (medium, derived from Thumbnail), Member Gallery + logged-in (full-res Master). Applies visible watermark (owner alias, site URL, serve date) at serve time — never burned into stored files. Enforces Owner Approval gate: images without approval are never served to unauthenticated viewers regardless of quality tier. Content Credentials (C2PA) are deferred to post-launch.

**Taxonomy Module**
Manages the immutable node hierarchy. Nodes are append-only: identity (id, name, slug) never changes, nodes are never deleted or merged. Parent and path may change only via an approved `taxonomy_reparent_proposal`. Feed roll-up uses materialised `path` prefix queries — no recursive CTE required. Interface exposes: `GetAncestors(nodeId)`, `ProposeReparent(...)`, `ApproveReparent(proposalId)`.

**Group Module**
Manages the Group lifecycle state machine: ACTIVE → DORMANT → ARCHIVED (terminal). A Group transitions to DORMANT automatically when below `member_threshold` for 90 days; archiving is a Site Admin decision. Each Group links to one or more taxonomy nodes via `group_taxonomy`. Multiple active Groups per node is intentional and not constrained. Group Admin appointment is managed here, scoped per Group.

**Post Module**
Manages photo post creation, EXIF display, Shooting Context, Owner Approval flag, and Critique Request flag. EXIF fields surfaced: shutter speed, aperture, ISO, focal length, camera make/model, date shot. GPS and serial are stripped at ingest and never stored. Appreciation (simple like count) lives in this module. Posts are owned by a member and belong to a Group; Member Gallery aggregation queries posts by owner across all Groups.

**Critique Module**
Manages structured Critique submission and display. Critiques are only possible on Posts with the Critique Request flag set. A Critique comprises Technical Scores (Exposure, Focus & Sharpness, Depth of Field, Post-processing) and Subjective Scores (Composition, Impact, Light, Storytelling / Subject), each 0–10, plus optional free text. Critique Criteria are configurable by Site Admin via a lookup table — not hardcoded. Aggregate scores (mean per criterion) are computed and displayed on the Post. One Critique per member per Post.

**Events Module**
Two distinct models. `Event`: formal, Group Admin-created, structured fields (location, date/time, description, RSVP). Appears in the Group's events calendar. `ShootInvite`: informal, any member can create, lightweight fields (location, date, "coming?" response). Does not appear in the formal calendar. The two types are never merged — they serve different social purposes and have different permission models.

**Member Gallery Module**
Aggregates all of a member's Posts across all Groups into a single paginated gallery. URL is system-generated in v1 (Custom Gallery URL deferred). Access tiers: unauthenticated — owner-approved thumbnails only; logged-in member — full-res Masters. Gallery page displays Post EXIF and Shooting Context.

**Identity & Roles Module**
Three roles: Member (default), Group Admin (scoped per Group, appointed by Site Admin), Site Admin (platform-wide, initially the founder). Group Admin powers are strictly scoped to their Group — they have no elevated access elsewhere. Role assignment is stored per (member, group) pair for Group Admin.

### Schema

The data model is documented in `docs/data-model.md`. v1 adds the following to that foundation:

- `app_user` — member identity, alias, editing software preference, account status
- `post` — photo post with EXIF fields, shooting context, owner approval flag, critique request flag, master/thumbnail blob references
- `appreciation` — (member_id, post_id) unique pairs
- `critique` — one per (member_id, post_id), FK to post
- `critique_score` — (critique_id, criterion_code, score) normalised rows
- `critique_criterion` — configurable lookup (code, label, type: technical/subjective, sort_order)
- `group_membership` — (member_id, group_id) with joined_at
- `group_admin` — (member_id, group_id) scoped admin appointment
- `event` — Group Admin-created, formal, with RSVP child table
- `event_rsvp` — (member_id, event_id, response)
- `shoot_invite` — member-created, lightweight, with response child table
- `shoot_invite_response` — (member_id, invite_id, coming)

### Privacy Compliance

- Account deletion flow built from day one: hard delete of `app_user` and PII fields; Posts may be retained in anonymised form at owner's discretion.
- EXIF stripping (GPS, device serial) enforced in the Image Ingest module — never stored.
- No member photo data passed to external AI APIs in v1 (AI Critique deferred).
- Privacy policy must be published before the platform accepts registrations.

### Commerce

Commerce features (print sales, booking, commissions) are explicitly out of scope — see ADR-0002. Member Gallery pages do not include any transactional UI.

---

## Testing Decisions

**What makes a good test:** Test external behaviour through the module's public interface, not implementation details. A test should break if the module does the wrong thing, not if internal method names change. Tests should be runnable in isolation without depending on other modules or live cloud services — use in-memory or containerised fakes at module boundaries.

**Modules to test:**

- **Image Ingest Module** — validate format rejection (non-JPG, oversized), EXIF stripping (assert GPS and serial fields absent from stored output), correct Master and Thumbnail dimensions. These are pure deterministic transformations and the highest-value tests in the codebase.
- **Image Serving Module** — quality tier selection logic (public → thumbnail, member → medium, gallery member → full-res), Owner Approval gate (assert unapproved images return 403/redirect regardless of tier), watermark application.
- **Taxonomy Module** — ancestor path queries (assert correct roll-up nodes returned for a given path), reparent proposal lifecycle (pending → approved → path updated; pending → rejected → path unchanged), immutability guards (assert node id/name/slug cannot be changed).
- **Group Module** — lifecycle state machine transitions (active → dormant at day 90, dormant → archived on Site Admin action), threshold mechanic (assert dormant timer resets on membership rebound), re-activation path.
- **Critique Module** — score submission validation (0–10 bounds, one critique per member per post), aggregate score calculation, criteria configurability (adding a criterion appears in subsequent critiques).
- **Events Module** — Event vs Shoot Invite permission model (assert members cannot create Events, Group Admins can; assert any member can create Shoot Invites), RSVP tracking, cancellation behaviour.

**Prior art:** The project is greenfield — no existing tests to reference. Establish the pattern with integration tests against a containerised PostgreSQL instance (Testcontainers for .NET) for database-touching modules, and pure unit tests for the Image Ingest transformation logic.

---

## Out of Scope

The following are explicitly deferred to post-launch per ADR-0005:

- AI Critique (inference infrastructure, quality validation, paid feature gate)
- Paid tier and billing (Stripe, subscription management, Clerk billing integration)
- Custom Gallery URL (vanity URLs for paid members)
- Content Credentials / C2PA invisible watermarking
- Thematic Galleries (cross-group tag aggregation)
- Post-event photo galleries
- Native mobile app (responsive web only in v1)

The following are permanently out of scope per ADR-0002:

- Commerce features of any kind (print sales, bookings, commissions, affiliate links)

---

## Further Notes

- The taxonomy is structural and permanent — nodes are never deleted or merged. Design and seed it carefully before launch; correcting it later requires the reparent proposal workflow.
- Group cold-start is a real risk. The platform launches with the founder seeding an initial Group in Brisbane. The threshold mechanic (default: 15 members) should be configurable per Group so early Groups can be given more time.
- Full-resolution images are never served publicly under any circumstances — this is the governing principle for all image serving decisions and must be enforced at the serving layer, not assumed at the storage layer.
- The visible watermark is applied at serve time. Stored Masters are clean originals — this gives flexibility to update the watermark format without reprocessing stored images.
- The data model separates Taxonomy (permanent, structural) from Groups (operational, lifecycle-managed). This is a deliberate architectural decision that makes feed roll-up independent of Group health.
