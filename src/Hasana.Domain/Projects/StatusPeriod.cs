namespace Hasana.Domain.Projects;

/// <summary>One calendar week, fortnight, month or quarter of a Status cadence, from its first day to its last.</summary>
public readonly record struct StatusPeriod(DateOnly First, DateOnly Last);
