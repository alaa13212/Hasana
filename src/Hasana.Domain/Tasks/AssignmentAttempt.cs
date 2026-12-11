using Hasana.Domain.Teams;

namespace Hasana.Domain.Tasks;

/// <summary>An attempt to assign a person to a team's task, with what the assigner may do to the team, whether it is lead-only, and the person's own role in it (null outside it).</summary>
public sealed record AssignmentAttempt(TeamRights Assigner, bool IsLeadOnly, TeamRole? AssigneeRole);
