# Photography Community Platform

A web-based platform for small, local photography communities — human-first, with structured groups, meetup coordination, and AI-assisted critique.

## Language

### Monetisation

**Free Tier**:
The default membership level. Includes: joining Groups, posting photos, giving and receiving Appreciation, participating in human Critique. No AI Critique, standard image quality serving, system-generated gallery URL.
_Avoid_: Basic plan, guest, free account

**Paid Tier**:
A single paid membership level, available monthly or annually (annual discounted). Includes all Free Tier features plus: AI Critique access, higher image quality serving, and Custom Gallery URL.
_Avoid_: Premium, pro, subscription plan

### Image Protection & Serving

**Visible Watermark**:
A text overlay applied automatically to all served images containing the owner's alias, the site URL, and the date. Applied at serve time, not burned into the stored original.
_Avoid_: Watermark, branding overlay

**Content Credentials**:
Invisible cryptographic provenance data embedded into image files using the C2PA standard. Survives most edits and re-saves. Applied alongside the Visible Watermark to all served images.
_Avoid_: Steganography, invisible watermark, digital fingerprint

**Image Quality Tier**:
The resolution and quality level at which an image is served, determined by the viewer's membership status. Public (no login): low-res thumbnail, owner-approved only. Member (logged in): medium resolution. Full resolution: served only within Member Galleries to logged-in members. Full-res is never served publicly under any circumstances.
_Avoid_: Image size, resolution tier, download quality

**Image Ingest**:
The pipeline run on every upload. Validates format (JPG only, 25MB max — RAW and PNG rejected at v1), strips GPS and device serial EXIF, resizes to a Master and a Thumbnail, then discards the upload. No original is stored.
_Avoid_: Upload processing, image pipeline

**Master**:
The single stored version of an uploaded photo. 2400px longest edge, JPG 85% quality. Never served directly — watermark and quality tier are applied at serve time.
_Avoid_: Source image, processed image, full-size

**Thumbnail**:
A small stored version of an uploaded photo. 800px longest edge, JPG 70% quality. Used in grid views, group browse, and public views.
_Avoid_: Preview, small image, icon

**Owner Approval**:
A flag set by the post owner at upload time permitting the image to appear in public-facing views (thumbnails, Thematic Galleries, Group browse). Without approval, the image is visible to members only.
_Avoid_: Public flag, sharing permission, visibility setting

### Galleries & Portfolios

**Member Gallery**:
A personal portfolio page for every member, aggregating their posts across all Groups. Gives photographers without a personal website a persistent, shareable home for their work.
_Avoid_: Portfolio, profile page, photo stream

**Custom Gallery URL**:
A paid upgrade allowing a member to claim a vanity URL for their Member Gallery (e.g. `platform.com/~username`). Default URLs are system-generated.
_Avoid_: Custom domain, vanity URL, personal URL

**Thematic Gallery**:
An auto-generated gallery of photos sharing a taxonomy tag, aggregated across all Groups (e.g. all "Birds" photos platform-wide). Populated by photo tags using the same taxonomy as Groups.
_Avoid_: Tag gallery, global gallery, discover feed

### Meetups & Events

**Event**:
A formal group activity created by a Group Admin. Has structured fields: location, date/time, description, and RSVP. Appears in the Group's events calendar.
_Avoid_: Meetup, club event, organised shoot

**Shoot Invite**:
An informal, member-created invitation to shoot at a location. Lightweight — location, date, and a "coming?" response. Does not appear in the formal events calendar.
_Avoid_: Casual meetup, shoot post, outing

**RSVP**:
A member's response to an Event indicating attendance intent. Tracks headcount for the Group Admin. Not used on Shoot Invites.
_Avoid_: Registration, sign-up, booking

### Photo Posts

**Post**:
A single uploaded photo with associated metadata, appreciation, and optional critique. The atomic unit of content on the platform.
_Avoid_: Image, upload, submission

**Post Metadata**:
Data attached to a Post. Comprises: auto-extracted EXIF (shutter speed, aperture, ISO, focal length, camera make/model, date shot) and optional user-supplied context (free text). GPS and device serial numbers are always stripped on upload.
_Avoid_: Photo data, image info, EXIF

**Shooting Context**:
Optional free-text field on a Post where the owner describes conditions, intent, or equipment notes not captured by EXIF. Valid for all camera types including phones.
_Avoid_: Shooting notes, photo description, caption

### Critique & Ratings

**Critique**:
Structured feedback on a photo, comprising Technical Scores and Subjective Scores. Opt-in per post — the owner chooses whether to invite critique or appreciation only.
_Avoid_: Review, feedback, comment

**Technical Score**:
A 0–10 rating on objective, craft-based criteria: Exposure, Focus & Sharpness, Depth of Field, Post-processing. Reflects camera and editing skill, not artistic vision.
_Avoid_: Objective score, camera score

**Subjective Score**:
A 0–10 rating on artistic, eye-based criteria: Composition, Impact, Light, Storytelling / Subject. Reflects artistic vision, not technical craft.
_Avoid_: Artistic score, creative score

**Critique Criteria**:
The individual dimensions within Technical and Subjective scores. Configurable by Site Admin; defaults are: Exposure, Focus & Sharpness, Depth of Field, Post-processing (technical) and Composition, Impact, Light, Storytelling / Subject (subjective). Genre groups may substitute criteria (e.g. Wildlife replaces Storytelling with Behaviour / Moment).
_Avoid_: Scoring categories, rubric

**Appreciation**:
A simple like on a post — no scores, no criteria. The default interaction mode; critique is opt-in.
_Avoid_: Like, reaction, upvote

**Critique Request**:
A flag set by the post owner at upload time indicating they welcome structured critique. Without this flag, members can only give Appreciation.
_Avoid_: Feedback request, critique flag

**AI Critique**:
Critique generated by the AI inference service. Produces scores on the same Technical and Subjective criteria as human raters, plus a free-text advisory section with improvement suggestions. Always labelled as AI-generated in the UI. A paid feature, triggered on user request only.
_Avoid_: Auto-critique, AI feedback, AI review

**Editing Software Preference**:
A user profile setting specifying the member's post-processing tool (e.g. Lightroom, Capture One, Darktable, phone editor). AI Critique advisory text uses this to make tool-specific suggestions. If unset, advice is tool-agnostic.
_Avoid_: Software setting, tool preference

### Community Structure

**Group**:
A community node in the taxonomy tree, defined by geography (e.g. Ipswich, SE Qld) or genre (e.g. Wildlife, Birds). A Group is the primary unit of membership and content.
_Avoid_: Club, channel, community, forum

**Node**:
Synonym for Group when discussing the taxonomy tree structure. Prefer "Group" in product/UI language; "node" is acceptable in technical/data-model discussions.

**Taxonomy**:
The hierarchy of Groups. Geography and genre are separate trees. A Group may belong to one parent in each tree.
_Avoid_: Category tree, tag hierarchy

**Parent Group**:
The next Group up the taxonomy from a given Group (e.g. SE Qld is the parent of Ipswich). Members of a Group are implicitly followed by ancestor Groups for feed roll-up, but ancestor membership is not social — no notifications, not listed as a member.
_Avoid_: Super-group, umbrella group

**Membership**:
An explicit act of joining a Group. Distinct from feed roll-up, which is automatic and invisible. A member appears in the Group's member list and receives notifications.
_Avoid_: Subscription, follow, enrollment

**Group Admin**:
A trusted member appointed by Site Admin to moderate a specific Group. Can pin, remove posts, remove members, and close threads. Cannot edit other members' content. Does not automatically have these powers in any other Group.
_Avoid_: Moderator, group owner, group manager

**Site Admin**:
The platform operator (initially the founder). Has override powers across all Groups and is the only role that can create Groups or appoint Group Admins.
_Avoid_: Super admin, platform admin

**Group Lifecycle**:
⚠️ OPEN DESIGN QUESTION — The states Active / Dormant / Archived are agreed in principle, but the interaction with the taxonomy is unresolved. Taxonomy nodes are structural (define hierarchy); Group lifecycle is operational. Archiving an intermediate node (e.g. SE Qld) has unclear consequences for child nodes (Ipswich, Gold Coast). Requires a dedicated design session before implementation.

**Threshold**:
The point at which a Group is considered viable on its own — members stop rolling up to the Parent Group for feed purposes. Triggered automatically when a Group reaches a configurable member count (default: 15).
