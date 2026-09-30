# Identity

Member registration, public identity, platform roles, and account lifecycle including privacy compliance. Every participant is a Member; two elevated roles (Group Admin, Site Admin) grant scoped or platform-wide powers.

## Language

**Member**:
A registered participant on the platform. The default role after registration. Every Member receives a Member Gallery.
_Avoid_: User, account holder, subscriber, registered user

**Alias**:
The public-facing display name chosen by a Member at registration. Appears on Posts, Critiques, watermarks, and gallery URLs. Not necessarily a real name.
_Avoid_: Username, display name, handle, nickname

**Group Admin**:
A trusted Paid Tier Member appointed by the Site Admin to moderate a specific Group. The role ends immediately if the Member's Paid Tier lapses and is not restored on renewal; only the Site Admin can re-appoint. Powers are strictly scoped to that Group — pin and remove Posts, remove Members, remove abusive Critiques, create Events. No elevated access elsewhere.
_Avoid_: Moderator, group owner, group manager, admin

**Site Admin**:
The platform operator (initially the founder). Platform-wide override powers. The only role that can create Taxonomy Nodes, appoint Group Admins, rename or re-link Groups, archive Groups, grant the Paid Tier, and grant or revoke the Site Admin role (there is always at least one). Also creates Groups, though Paid Tier Members can start their own (ADR-0011).
_Avoid_: Super admin, platform admin, system admin

**Free Tier**:
The default membership level. Includes joining Groups, posting, Appreciation, and human Critique. Up to 10 Exhibited Works. No AI Critique; standard Image Quality Tier; system-generated Gallery URL.
_Avoid_: Basic plan, guest, free account

**Paid Tier**:
A single paid membership level (monthly or annual, annual discounted). Adds unlimited Exhibited Works, Series, seeing how other Members' Works progressed across Follow-ups, AI Critique, higher Image Quality Tier, and Custom Gallery URL. Granted by the Site Admin until billing exists.
_Avoid_: Premium, pro, subscription plan

**Editing Software Preference**:
A Member profile setting naming their primary post-processing tool (e.g. Lightroom, Capture One, Darktable, phone editor). Used by AI Critique to give tool-specific suggestions. Deferred to post-launch.
_Avoid_: Software setting, tool preference, editing app

**Account Deletion**:
A Member's right to permanently remove their account and personal data, built in from day one to comply with the Australian Privacy Act 1988. Hard-deletes `app_user` and PII fields, and by default every Work, Version, Series, and Post the Member owns. The Member may opt to keep their Posts in anonymised form, each showing only its own Version. Critiques the Member wrote on others' Posts are anonymised.
_Avoid_: Account removal, data wipe, deactivation (deactivation ≠ deletion)
