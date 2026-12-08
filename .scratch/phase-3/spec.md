# Hasana Phase 3: Breadth, and after

Status: needs-triage

Decisions already made for Phase 3 and beyond, kept here so they survive until each is specified with `/to-spec`. Phase 1 is in `../phase-1/spec.md`; its "Leave room for later phases" decisions keep these possible.

## Phase 3 scope

Forms (including intake forms per request type), rules (automation), task and project templates, Goals, Slack, reports on review wait time, My Tasks sections, likes, keyboard shortcuts, Calendar view.

## Decided so far

### Forms and rules meet team assignment

- Intake forms per request type, with required fields (for example a design team asking size, format and deadline). Until they ship, a request carries its details in the description. The Phase 1 "intake form required" team policy was dropped and returns with them.
- Where a form or rule assigns work, the team assignment rules win: a form or rule assigns into a team's Intake, never straight to a person in another team.

### Notifications

- Slack is the first channel outside the app.
- No email digest until after Phase 3. When it ships, its only settings are send time, days, and skipping an empty email. Options considered for its shape: by queue, since yesterday, or as an agenda.

### Reports

- Cycle time split into working time and review wait time.
- Review lateness shown per reviewer (Phase 1 already shows a late review in the reviewer's queue).

### Likes and My Tasks sections

- Task and comment likes are imported from Asana in Phase 1 and stay hidden; they appear when likes ship.
- My Tasks sections are not imported (Asana shows them only to their owner), so they start empty.

### Kept from Asana as-is

- Templates, Goals, keyboard shortcuts and Calendar view behave as in Asana unless a rule above says otherwise.

## After Phase 3, not yet phased

- A drafts system, so half-written text survives a failed sign-in re-check.
- Search: Arabic diacritics and tatweel, alef forms, ya and alef maqsura, ta marbuta and ha, Arabic roots and patterns, typo tolerance. Letter forms run in Hasana's code before indexing (ADR 0008).
- Sign-in: provider presets (Google, Microsoft Entra), passkeys. SAML is not planned.
- Workspace export and import (a database backup plus files moves a workspace until then).
- Helm chart, when someone needs it.
- Further interface languages as community pull requests, after the first stable release.
- Importers other than Asana (Jira, CSV).
- A hosted service: multi-tenancy, signup, billing, per-organisation domains (ADR 0006 keeps the way open).
