# Build Hasana instead of extending Jira

No existing work manager has Reviews (verdicts, rounds, deliverables with their own reviewers, mirrored GitHub verdicts, a due date that pauses while a review waits), so Hasana is built from scratch rather than run as Jira with a custom Reviews add-on. Reviews would be custom code on Jira too, and Jira would also give up multi-homing (a Backlog task joining a Delivery project) and the Asana-like, ball-in-court interface the prototype confirmed; it would save only the parts cheapest to build, team-limited assignees and the completion filter.

## Considered Options

- **Jira Cloud with Service Management and a Forge Reviews app**: rejected; a work item lives in one space, Service Management approvals have two verdicts and no rounds, and Jira automation has no trigger for a submitted PR review.
- **Linear or Asana with an API-backed Reviews service**: rejected; neither enforces team-based assignment, and Reviews would sit in a separate app beside them.
