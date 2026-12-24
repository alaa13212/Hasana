namespace Hasana.Domain.Goals;

/// <summary>A number of a goal with what it counts.</summary>
/// <param name="Unit">The unit as typed; empty for a percentage.</param>
public readonly record struct GoalAmount(GoalMeasureKind Kind, string Unit, decimal Number);
