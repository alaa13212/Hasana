namespace Hasana.Domain.Rules;

/// <summary>One Branch a task took.</summary>
/// <param name="Place">Where the Branch stood in its set, counting from 1.</param>
/// <param name="ConditionsText">The filter the task passed, as <see cref="RuleBranch.ConditionsText" />; null for Otherwise.</param>
public sealed record RuleRouteStep(int Place, string? ConditionsText);
