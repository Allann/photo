# Australian Privacy Act compliance is a v1 requirement, not post-launch

The platform collects personal data (name/alias, email, uploaded photos, EXIF metadata) and is subject to the Privacy Act 1988 (Cth) and the Australian Privacy Principles (APPs). Compliance is non-negotiable and must be designed in from the start — retrofitting account deletion, data purpose limitation, and breach notification is significantly harder than building it correctly initially.

## v1 compliance requirements

- Privacy policy published before launch covering: what is collected, why, retention periods, and how to request access or deletion
- Account deletion flow that removes or anonymises all personal data (posts may be retained in anonymised form at owner's discretion)
- GPS and device serial data stripped from all uploaded images at ingest (already captured in ADR-0003)
- No personal data used for AI training without explicit opt-in
- Data breach notification process documented internally

## Consequences

- The data model must support hard account deletion from day one
- Image ingest pipeline must strip identifying EXIF fields before storage, not just before serving
- A privacy policy must be drafted before the platform accepts registrations
