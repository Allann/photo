# Critique Vertical

**Context document**: `photo.Api/Features/Critique/CONTEXT.md`
**Feature slice**: `photo.Api/Features/Critique/`
**Database tables**: `critique`, `critique_score`, `critique_criterion`, `appreciation`

Manages all feedback mechanisms on Posts. Appreciation is the default (any Post, any Member). Critique is structured and opt-in per Post via the Critique Request flag. One Critique per Member per Post.

## Two distinct interactions

| | Appreciation | Critique |
|---|---|---|
| Available on | Any Post | Posts with Critique Request flag only |
| Who can give | Any Member | Any Member |
| Structure | Simple count | Technical + Subjective scores + optional text |
| Stored as | `appreciation(member_id, post_id)` | `critique` + `critique_score` rows |
| Limit | No limit per member | One per Member per Post |

## Critique structure

A Critique comprises:
- **Technical Scores** (0–10 each): Exposure, Focus & Sharpness, Depth of Field, Post-processing
- **Subjective Scores** (0–10 each): Composition, Impact, Light, Storytelling / Subject
- **Free text** (optional): explanation and suggestions

Aggregate scores (mean per criterion) are computed and displayed on the Post.

## Criteria configurability

Criteria are stored in `critique_criterion(code, label, type, sort_order)` — not hardcoded. Site Admin can add, remove, or reorder criteria. Genre Groups may substitute criteria (e.g. Wildlife replaces Storytelling / Subject with Behaviour / Moment).

## AI Critique (deferred)

Post-launch, Paid Tier only. Produces scores on the same criteria as human raters plus a free-text advisory section. Uses the Member's Editing Software Preference (from [[Identity Vertical]]) for tool-specific suggestions. Always labelled as AI-generated. Triggered on user request — never automatic.

**Do not build AI Critique infrastructure in v1.**

## Key invariants

- Critique is only possible on Posts with `post.critique_requested = true`
- Maximum one Critique per `(member_id, post_id)` pair
- Criteria scores are validated 0–10 at the boundary

## Test priorities

- Score submission validation: 0–10 bounds enforced, one Critique per Member per Post
- Critique blocked on Posts without Critique Request flag
- Aggregate score calculation: mean per criterion computed correctly
- Criteria configurability: adding a criterion appears in subsequent Critiques

## Related

[[Verticals Index]] | [[Posts Vertical]] | [[Identity Vertical]]
