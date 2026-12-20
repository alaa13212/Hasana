namespace Hasana.Domain.Projects;

/// <summary>A Status update owed: the due day of its period, whether it passed, and the day of the latest update or cadence change.</summary>
public readonly record struct StatusOwing(DateOnly DueDate, bool IsLate, DateOnly Since);
