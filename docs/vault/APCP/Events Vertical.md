# Events Vertical

**Context document**: `photo.Api/Features/Events/CONTEXT.md`
**Feature slice**: `photo.Api/Features/Events/`
**Database tables**: `event`, `event_rsvp`, `shoot_invite`, `shoot_invite_response`

Manages two distinct types of Group activity coordination. The two types are never merged — different permission models, different social purpose, different data models.

## Two distinct models

| | Event | Shoot Invite |
|---|---|---|
| Created by | Group Admin only | Any Member |
| Fields | Location, date/time, description, RSVP | Location, date, "coming?" response |
| Appears in calendar | Yes | No |
| Response model | RSVP (attendance intent) | "coming?" (informal, no commitment) |
| Tables | `event`, `event_rsvp` | `shoot_invite`, `shoot_invite_response` |

## Key invariants

- Members cannot create Events — only Group Admins can
- Any Member can create a Shoot Invite in a Group they belong to
- Events and Shoot Invites are never displayed interchangeably in the UI — the distinction is intentional and must be surfaced

## RSVP

Tracks attendance intent per `(member_id, event_id)`. Used by Group Admin for headcount. Not a booking system — there is no payment, confirmation, or capacity limit in v1.

## Test priorities

- Permission model: assert Members cannot create Events; assert Group Admins can
- Permission model: assert any Member can create a Shoot Invite
- RSVP tracking: response recorded and retrievable per event
- Cancellation: cancelled Event removes it from the calendar; existing RSVPs are preserved for audit

## Related

[[Verticals Index]] | [[Groups Vertical]] | [[Identity Vertical]]
