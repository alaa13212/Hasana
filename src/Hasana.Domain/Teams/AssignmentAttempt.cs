namespace Hasana.Domain.Teams;

/// <summary>An attempt to assign a person to a team's task: what the assigner may do, whether the team is lead-only, and the person's own role (null outside the team).</summary>
public sealed record AssignmentAttempt(TeamRights Assigner, bool IsLeadOnly, TeamRole? AssigneeRole);
