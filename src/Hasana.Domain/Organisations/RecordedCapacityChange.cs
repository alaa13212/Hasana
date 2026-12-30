using Hasana.Domain.Capacity;

namespace Hasana.Domain.Organisations;

/// <summary>What the change list records of a change to the Organisation default of a Weekly capacity, null for none before or after.</summary>
public readonly record struct RecordedCapacityChange(WeeklyCapacityMeasure Measure, decimal? From, decimal? To);
