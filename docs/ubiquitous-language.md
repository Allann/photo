# Ubiquitous Language

Terms used throughout the codebase, API contracts, database schema, and all written communication about this platform. When in doubt, use the preferred term. Avoid the listed alternatives — they introduce ambiguity and break shared understanding.

This document is normative. Pull requests that introduce avoided terms in identifiers, comments, API surfaces, or UI copy should be corrected before merge.

---

## Members & Roles

### Member
A registered user of the platform. The default role after registration. Can join Groups, post photos, give Appreciation, submit Critique, create Shoot Invites, and respond to Events and Shoot Invites. Every member gets a Member Gallery.
_Database:_ `app_user`
_Avoid:_ User, account holder, subscriber, registered user

### Alias
The public-facing display name chosen by a Member at registration. Used everywhere the member is visible — posts, critiques, watermarks, gallery URLs. Not necessarily a real name.
_Database:_ `app_user.alias`
_Avoid:_ Username, display name, handle, nickname

### Group Admin
A trusted Paid Tier Member appointed by the Site Admin to moderate a specific Group, or who started the Group themselves (ADR-0011). The role ends immediately if the Member's Paid Tier lapses and is not restored on renewal; only the Site Admin can re-appoint. Powers are strictly scoped to that Group: pin and remove Posts, remove Members, remove abusive Critiques, create Events. Cannot edit other members' content and has no elevated access in any other Group.
_Database:_ `group_admin(member_id, group_id)`
_Avoid:_ Moderator, group owner, group manager, admin

### Site Admin
The platform operator (initially the founder). Has override powers across all Groups. The only role that can create taxonomy nodes, appoint Group Admins, rename or re-link Groups, and archive Groups. Creates Groups too, though Paid Tier Members can also start their own (ADR-0011).
_Avoid:_ Super admin, platform admin, system admin

### Free Tier
The default membership level. Includes joining Groups, posting photos, giving and receiving Appreciation, and participating in human Critique. Up to 10 Exhibited Works. No AI Critique, standard Image Quality Tier, system-generated Gallery URL.
_Avoid:_ Basic plan, guest, free account

### Paid Tier
A single paid membership level (monthly or annual, annual discounted). Includes all Free Tier features plus: unlimited Exhibited Works, Series, seeing how other Members' Works progressed across Follow-ups, AI Critique access, higher Image Quality Tier, and Custom Gallery URL.
_Avoid:_ Premium, pro, subscription plan

---

## Community Structure

### Group
A community node in the Taxonomy, defined by geography (e.g. Ipswich, SE Qld) or subject matter (e.g. Wildlife, Birds). The primary unit of Membership and content. A Group can be linked to one or more Taxonomy Nodes — one from the geographic tree, one from the subject-matter tree, or both. Multiple Groups can be active on the same Taxonomy Node concurrently.
_Database:_ `photo_group`
_Avoid:_ Club, channel, community, forum

### Taxonomy
The permanent hierarchy of Nodes across two independent trees: **geographic** (Australia → Queensland → SE Qld → Ipswich) and **subject matter** (Wildlife → Mammals). Defines feed roll-up regardless of Group lifecycle state. Nodes are never deleted, renamed, or merged.
_Avoid:_ Category tree, tag hierarchy, topic tree

### Node
A single entry in the Taxonomy tree. Synonymous with "taxonomy node" in technical/data-model discussions. Prefer "Group" when referring to the community layer; use "Node" only when discussing the structural hierarchy.
_Database:_ `taxonomy_node`
_Avoid:_ Category, tag, topic (in the structural sense)

### Parent Group / Parent Node
The next Node up the Taxonomy from a given Node (e.g. SE Qld is the parent of Ipswich). Feed Roll-up follows parent relationships automatically. Being the parent of a node does not make you a member of its Groups — ancestry is structural, not social.
_Avoid:_ Super-group, umbrella group, ancestor group

### Membership
An explicit act of joining a Group. A Member who joins appears in the Group's member list and receives notifications for that Group. Distinct from Feed Roll-up, which is automatic and invisible.
_Database:_ `group_membership(member_id, group_id)`
_Avoid:_ Subscription, follow, enrollment

### Threshold
The member count at which a Group is considered self-sustaining. Configurable per Group (default: 15). When a Group falls below Threshold for 90 consecutive days it transitions to Dormant. When it rises back above Threshold the Dormant timer resets.
_Database:_ `photo_group.member_threshold`
_Avoid:_ Quorum, minimum size, viability count

### Group Lifecycle
The operational states of a Group: **Active** → **Dormant** → **Archived**. Active: at or above Threshold. Dormant: below Threshold for 90 days — Feed Roll-up continues, content is visible, no new posts. Archived: terminal, read-only, Site Admin decision. Taxonomy Node links and all content are preserved after archiving.
_Database:_ `photo_group.status_code`, `group_status` lookup table
_Open question:_ Archiving an intermediate node (e.g. SE Qld) while child Groups remain active has unresolved consequences for the taxonomy hierarchy. Requires a dedicated design session before implementation.
_Avoid:_ Group status, group state (as a general term — use the specific state names)

### Feed Roll-up
The automatic aggregation of content from child Nodes up through their ancestors in the Taxonomy. A Post in "Gold Coast Photography" appears in the feeds of SE Qld, Queensland, and Australia without any action by the poster. Roll-up follows the Taxonomy path, not Group lifecycle — a Node with no active Group passes its children's content upward transparently.
_Database:_ Implemented via `taxonomy_node.path` prefix queries on `group_taxonomy`
_Avoid:_ Feed aggregation, content inheritance, parent feed

### Reparent Proposal
A formal request to move a Taxonomy Node to a different Parent Node. Proposed by a Group Admin, approved or rejected by the Site Admin. On approval, the Node's `parent_id` and `path` are updated. The Node's `id`, `name`, and `slug` never change.
_Database:_ `taxonomy_reparent_proposal`
_Avoid:_ Node move, taxonomy edit, restructure request

---

## Photo Posts

### Post
A specific Version of a Work placed in one Group, where it receives Appreciation and optional Critique. Belongs to one Group and one Member, and shows the same Version for its whole life. Deleting a Post removes it from the Group; the Work remains with its owner.
_Database:_ `post`
_Avoid:_ Image, upload, submission, photo

### Follow-up
A Post of a later Version of a Work that already has a Post in the same Group. The earlier and later Posts link to each other so the Group can see how the Work progressed. Once a Follow-up exists, Guests and Free Tier Members see only the latest Post of that Work in the Group, except earlier Posts they wrote a Critique on; stepping through the progression is Paid Tier. The owner always sees all their own Posts and progression.
_Avoid:_ Repost, update, resubmission, edit

### Post Metadata
The information shown with a Post: its Version's auto-extracted EXIF (shutter speed, aperture, ISO, focal length, camera make/model, date shot) and Version Note, and its Work's Shooting Context. GPS coordinates and device serial numbers are always stripped at Image Ingest and are never stored.
_Avoid:_ Photo data, image info, EXIF (as a general label in the UI)

### Shooting Context
Optional free text on a Work where the owner describes conditions, intent, or equipment notes not captured by EXIF. Written once and shown wherever the Work appears. Valid for all camera types including phones.

### Version Note
Optional short text on a Version describing what changed from the previous Version (e.g. "pulled highlights back after feedback"). Shown in the Work's progression and on Follow-ups.
_Avoid:_ Changelog, edit note, revision comment, caption
_Avoid:_ Shooting notes, photo description, caption, context notes

### Owner Approval
A flag set by the post owner permitting guests to see the Post in Group browse and Thematic Galleries. Without Owner Approval, the Post is visible to logged-in Members only. Independent of whether the Work is Exhibited.
_Database:_ `post.owner_approved`
_Avoid:_ Public flag, sharing permission, visibility setting, public post

### Critique Request
A flag set by the post owner at upload time indicating structured Critique is welcome on this Post. Without this flag, Members can only give Appreciation.
_Database:_ `post.critique_requested`
_Avoid:_ Feedback request, critique flag, open for critique

---

## Image Pipeline

### Image Ingest
The processing pipeline run on every photo upload. Validates format (JPG only, 25 MB max — RAW and PNG rejected), strips GPS coordinates and device serial EXIF fields, resizes to a Master and a Thumbnail, then discards the original. No original is ever stored.
_Avoid:_ Upload processing, image pipeline, image processing

### Master
The single stored version of an uploaded photo after ingest. 2400 px longest edge, JPG 85% quality. Never served directly — the Image Serving Module applies watermark and quality tier at serve time.
_Database:_ `post.master_blob_id`
_Avoid:_ Source image, processed image, full-size, original

### Thumbnail
A small stored version of an uploaded photo after ingest. 800 px longest edge, JPG 70% quality. Used in grid views, group browse, and public views.
_Database:_ `post.thumbnail_blob_id`
_Avoid:_ Preview, small image, icon, low-res

### Image Quality Tier
The resolution and quality level at which an image is served, determined by the viewer's authentication state and context:
- **Public (not logged in):** Thumbnail only; the Post must be Owner Approved, or the Work Exhibited
- **Public, Paid Tier Member Gallery:** Medium resolution for the Exhibited Works of a Paid Tier Member
- **Member (logged in):** Medium resolution (derived from Master); any Post the Member may see
- **Member Gallery + logged in:** Full resolution from Master

Full resolution is never served publicly under any circumstances.
_Avoid:_ Image size, resolution tier, download quality

### Visible Watermark
A text overlay applied automatically to all served images containing the owner's Alias, the site URL, and the serve date. Applied at serve time by the Image Serving Module — never burned into stored Masters or Thumbnails. This allows the watermark format to be updated without reprocessing stored files.
_Avoid:_ Watermark (alone — too vague), branding overlay

### Content Credentials
Invisible cryptographic provenance data embedded into served image files using the C2PA standard. Survives most edits and re-saves. Deferred to post-launch.
_Avoid:_ Steganography, invisible watermark, digital fingerprint, C2PA (in product/UI language)

---

## Appreciation & Critique

### Appreciation
A simple acknowledgement on a Post — equivalent to a like. The default interaction mode. Any Member can give Appreciation to any Post. No criteria, no scores.
_Database:_ `appreciation(member_id, post_id)`
_Avoid:_ Like, reaction, upvote, star

### Critique
Structured feedback on a Post, comprising Technical Scores and Subjective Scores plus optional free text. Only available on Posts with a Critique Request flag. One Critique per Member per Post.
_Database:_ `critique`
_Avoid:_ Review, feedback, comment, rating

### Technical Score
A 0–10 rating on objective, craft-based criteria reflecting camera and editing skill, not artistic vision. Default criteria: Exposure, Focus & Sharpness, Depth of Field, Post-processing.
_Database:_ `critique_score` rows where `criterion_type = 'technical'`
_Avoid:_ Objective score, camera score, skill score

### Subjective Score
A 0–10 rating on artistic, eye-based criteria reflecting creative vision, not technical craft. Default criteria: Composition, Impact, Light, Storytelling / Subject.
_Database:_ `critique_score` rows where `criterion_type = 'subjective'`
_Avoid:_ Artistic score, creative score, feeling score

### Critique Criteria
The individual dimensions within Technical and Subjective scores. Configurable by Site Admin via a lookup table — not hardcoded. Genre Groups may substitute criteria (e.g. Wildlife replaces Storytelling / Subject with Behaviour / Moment).
_Database:_ `critique_criterion(code, label, type, sort_order)`
_Avoid:_ Scoring categories, rubric, dimensions

### AI Critique
Critique generated by the AI inference service. Produces scores on the same Technical and Subjective Criteria as human raters, plus a free-text advisory section with improvement suggestions. Always labelled as AI-generated in the UI. A Paid Tier feature, triggered on user request only. Uses the Member's Editing Software Preference to tailor tool-specific advice. Deferred to post-launch.
_Avoid:_ Auto-critique, AI feedback, AI review, automated feedback

### Editing Software Preference
A Member profile setting specifying their primary post-processing tool (e.g. Lightroom, Capture One, Darktable, phone editor). AI Critique advisory text uses this to give tool-specific suggestions. If unset, advice is tool-agnostic.
_Database:_ `app_user.editing_software`
_Avoid:_ Software setting, tool preference, editing app

---

## Galleries

### Member Gallery
A Member's persistent, shareable page for showing their Exhibited Works to the public — a replacement for a personal website. Independent of Groups: a Work can appear here without ever being Posted. URL is system-generated in v1.
_Avoid:_ Portfolio, profile page, photo stream, personal gallery

### Exhibited
The state of a Work its owner has chosen to show in their Member Gallery. Exhibiting is the owner's approval for anyone, including guests, to view the Work there. A Work that is not Exhibited is still owned, versioned, and Postable, but appears only to its owner. Free Tier Members may Exhibit up to 10 Works; Versions do not count separately.
_Avoid:_ Published, public, featured, showcased, listed

### Work
A single photograph a Member has shared to the platform, owned by that Member and independent of any Group. Holds an ordered history of Versions. The owner may delete a Version or the whole Work at any time; its Posts, with their Critiques and Appreciation, go with it. The Member's local files are never affected.
_Avoid:_ Image, upload, photo, asset, shared image

### Version
One uploaded rendition of a Work. Versions are ordered so the owner and viewers can see how the Work progressed; one Version is the Work's current Version. A Version exists only because the owner chose to add it to that Work — it may come from any source image, and Works are never merged automatically.
_Avoid:_ Revision, edit, copy, iteration

### Series
A named, ordered selection of a Member's Exhibited Works shown in their Member Gallery, with an optional description. A Work may belong to several Series. Paid Tier.
_Avoid:_ Album, set, collection, portfolio, project

### Studio
A Member's private, owner-only space for managing all their Works — Exhibited or not — including Versions, Posts, Exhibiting, and Series. Never visible to anyone else.
_Avoid:_ Dashboard, library, my photos, admin, portfolio manager

### Custom Gallery URL
A Paid Tier upgrade allowing a Member to claim a vanity URL for their Member Gallery (e.g. `platform.com/~alias`). Default URLs are system-generated. Deferred to post-launch.
_Avoid:_ Custom domain, vanity URL, personal URL

### Thematic Gallery
An auto-generated gallery of Posts sharing a Taxonomy tag, aggregated across all Groups (e.g. all "Birds" Posts platform-wide). Populated by Post tags using the same Taxonomy as Groups. Deferred to post-launch.
_Avoid:_ Tag gallery, global gallery, discover feed, topic gallery

---

## Events & Meetups

### Event
A formal group activity created by a Group Admin. Has structured fields: location, date/time, description, and RSVP. Appears in the Group's events calendar. Members cannot create Events.
_Database:_ `event`
_Avoid:_ Meetup, club event, organised shoot, activity

### Shoot Invite
An informal, member-created invitation to shoot at a location. Lightweight fields: location, date, and a "coming?" response. Does not appear in the formal events calendar. Any Member can create a Shoot Invite. Clearly distinct from an Event — different permission model, different social purpose.
_Database:_ `shoot_invite`
_Avoid:_ Casual meetup, shoot post, outing, informal event

### RSVP
A Member's response to an Event indicating attendance intent. Used by the Group Admin to track headcount. Not used on Shoot Invites — those use a separate "coming?" response model.
_Database:_ `event_rsvp(member_id, event_id, response)`
_Avoid:_ Registration, sign-up, booking, attendance confirmation

---

## Privacy & Compliance

### EXIF Stripping
The removal of GPS coordinates and device serial numbers from uploaded photos during Image Ingest. Performed before storage — these fields are never written to the database or blob storage. Other EXIF fields (shutter speed, aperture, ISO, focal length, camera make/model, date shot) are retained and displayed.
_Avoid:_ Privacy filter, metadata removal, EXIF cleaning

### Account Deletion
A Member's right to permanently remove their account and personal data, built into the platform from day one to comply with the Australian Privacy Act 1988. Hard deletes `app_user` and PII fields, and by default every Work, Version, Series, and Post the Member owns. The Member may opt to keep their Posts in anonymised form, each showing only its own Version. Critiques the Member wrote on others' Posts are anonymised.
_Avoid:_ Account removal, data wipe, deactivation (deactivation ≠ deletion)

---

## Technical / Data Model Terms

These terms are acceptable in code, schema, and internal documentation but should not appear in product or UI copy.

| Term | Meaning |
|---|---|
| `path` | Materialised ancestry string on `taxonomy_node` (e.g. `/aus/qld/se-qld/ipswich`). Used for feed roll-up prefix queries without recursive CTEs. |
| `group_taxonomy` | Join table linking a `photo_group` to one or more `taxonomy_node` rows. |
| `master_blob_id` / `thumbnail_blob_id` | Azure Blob Storage references on a `post`. |
| `status_code` | The current Group Lifecycle state on `photo_group` (values: `active`, `dormant`, `archived`). |
| `critique_requested` | Boolean flag on `post` enabling Critique submission. |
| `owner_approved` | Boolean flag on `post` enabling public image visibility. |
| `proposal_status` | Lifecycle state of a Reparent Proposal (`pending`, `approved`, `rejected`). |

---

## Open Design Questions

**Group Lifecycle × Taxonomy interaction:** What happens when a Site Admin archives an intermediate taxonomy node that has active child Groups? For example, archiving "SE Qld" while "Ipswich Photography Club" and "Gold Coast Photographers" are both active. The consequences for feed roll-up, child Group visibility, and the taxonomy path are unresolved. This must be decided before implementing Group archiving for non-leaf nodes.
