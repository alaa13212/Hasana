namespace Hasana.Application.Rules;

/// <summary>Where a Rule of a project puts a task it assigns to a person.</summary>
/// <param name="TeamName">The name of the team the task then belongs to.</param>
/// <param name="IsDirect">Whether the task goes to the person at once, rather than to the team's Intake with them as Suggested assignee.</param>
public sealed record RuleAssignee(long PersonId, string TeamName, bool IsDirect);
