namespace Hasana.Domain.Goals;

/// <summary>How a sub-goal stands, as the goals above it count it.</summary>
/// <param name="Current">The number it is at, in <paramref name="Measure" />; null while it has none.</param>
/// <param name="Result">What it closed as; null while it is open.</param>
public readonly record struct SubgoalStanding(GoalMeasure Measure, decimal? Current, GoalStatus? Result);
