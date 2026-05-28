# Verticals Index

Nine bounded contexts. Each has a knowledge note here and a canonical `CONTEXT.md` for terminology.

| Vertical | Knowledge note | Context document |
|---|---|---|
| Identity | [[Identity Vertical]] | `photo.Api/Features/Identity/CONTEXT.md` |
| Taxonomy | [[Taxonomy Vertical]] | `photo.Api/Features/Taxonomy/CONTEXT.md` |
| Groups | [[Groups Vertical]] | `photo.Api/Features/Groups/CONTEXT.md` |
| Posts | [[Posts Vertical]] | `photo.Api/Features/Posts/CONTEXT.md` |
| Image Ingest | [[Image Ingest Vertical]] | `photo.Api/Features/ImageIngest/CONTEXT.md` |
| Image Serving | [[Image Serving Vertical]] | `photo.Api/Features/ImageServing/CONTEXT.md` |
| Critique | [[Critique Vertical]] | `photo.Api/Features/Critique/CONTEXT.md` |
| Events | [[Events Vertical]] | `photo.Api/Features/Events/CONTEXT.md` |
| Member Gallery | [[Member Gallery Vertical]] | `photo.Api/Features/MemberGallery/CONTEXT.md` |

## Context relationships (summary)

- **Taxonomy → Groups**: Groups link to Taxonomy Nodes; Feed Roll-up follows Node ancestry
- **Groups → Posts / Events**: Posts and Events are scoped to a Group
- **Posts → Image Ingest → Image Serving**: upload triggers ingest; serving reads the output
- **Posts → Critique**: Critique requires the Critique Request flag on a Post
- **Posts → Member Gallery**: gallery aggregates all Posts by a Member across Groups
- **Identity → all**: Member is the actor everywhere; Group Admin and Site Admin roles gate operations

## Related

[[APCP Index]]
