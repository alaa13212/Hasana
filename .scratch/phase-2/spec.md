# Hasana Phase 2: Planning

Status: needs-triage

Decisions already made for Phase 2, kept here so they survive until this phase is specified with `/to-spec`. Phase 1 is in `../phase-1/spec.md`; its "Leave room for later phases" decisions keep these possible.

## Scope

Timeline (Gantt) with dependencies, project status updates, portfolios, project Overview, named saved views, saved searches, Workload.

## Decided so far

### Projects in portfolios

- Each product has one portfolio holding its one Backlog and any number of Delivery projects. A Backlog task joins a Delivery project by multi-homing when it becomes part of a feature.
- In a portfolio, a Delivery project shows progress, status and finish date; a Backlog shows open count, throughput and oldest item.
- @mentions of portfolios start working when portfolios ship (Phase 1 already mentions people, tasks, teams and projects).

### Delivery projects and Backlogs

| | Delivery project | Backlog |
|---|---|---|
| Dates | Start and target finish, milestones | None at project level; tasks carry their own dates |
| Status updates | Required on a cadence (weekly by default): On track, At risk, Off track | Optional; health shown instead: open count, oldest item, throughput |
| Default views | Timeline with dependencies, List, Board | List grouped by section or priority, Board |
| Dependencies | Yes; moving a task shifts its dependents | Allowed, rarely used |
| Lifetime | Completed and archived | Never closes |

### Saved views and searches

- Named saved views per project and per person, shareable by link (Phase 1 ships only "save as default").
- Named saved searches, pinned to the sidebar. Phase 1 already gives every search a link that reopens it exactly; saved searches build on that query format.

### Kept from Asana as-is

- Timeline, project Overview, status updates and Workload behave as in Asana unless a rule above says otherwise.

## Open

- Whether Delivery project start and target finish dates and milestones arrive in Phase 1 (with project types) or with Timeline here.
- How Workload relates to the Phase 1 member load and capacity shown in triage.
