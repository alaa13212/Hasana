namespace Hasana.Application.ActivityGrids;

/// <summary>The first and the last day an Activity grid shows.</summary>
public readonly record struct ActivityGridDates(DateOnly From, DateOnly To);
