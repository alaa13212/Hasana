namespace Hasana.Server.Client.Components;

/// <summary>The two ends a date picker holds: an optional Start date and the date it ends on.</summary>
/// <param name="Start">The first day; null for a single date.</param>
/// <param name="End">The last day, or the single date; null for none.</param>
public readonly record struct DateRange(DateOnly? Start, DateOnly? End);
