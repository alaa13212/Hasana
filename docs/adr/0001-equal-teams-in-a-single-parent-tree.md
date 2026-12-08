# Equal team memberships in a single-parent team tree

A person may belong to several teams, all equal, with no home team, and a role in each; when teams disagree, the rules of the task's assignee team apply. Teams nest to any depth, each with at most one parent, and only lead and dispatcher rights flow down the tree, never membership. This keeps assignment rights with the team that owns the work: a home team would have pulled a reporting line into Hasana, and members rolling up the tree would let sibling teams skip each other's intake.

## Considered Options

- **One home team plus others** (the requirements' first proposal): rejected; nothing in Hasana needs a home team once rights are per team.
- **Flat teams, with an overseeing lead made dispatcher in each team**: rejected in favour of a tree, so a lead like the Art Director covers every team below without being added to each.
- **Direct assignment into other teams, granted to a role or by a team**: rejected; the suggested assignee and a Forward triage action are the only routes across teams.
