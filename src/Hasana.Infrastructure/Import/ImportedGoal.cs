using Hasana.Domain.Goals;

namespace Hasana.Infrastructure.Import;

/// <summary>A goal being made of a crawled one: what Asana holds of it, how it is measured, and the report of what it loses.</summary>
internal sealed record ImportedGoal(GoalFacts Facts, Goal Goal, AsanaGoalMeasure Measure, ImportReport Report);
