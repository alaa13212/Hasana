namespace Hasana.Domain.Tasks;

/// <summary>Where an assignment leaves a task: with a team and, when assigned directly, a person of it; with no person it waits in the team's Intake, perhaps with a Suggested assignee.</summary>
public readonly record struct AssignmentPlacement(long TeamId, long? AssigneeId = null, long? SuggestedAssigneeId = null);
