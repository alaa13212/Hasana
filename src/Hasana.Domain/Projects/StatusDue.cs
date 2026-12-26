namespace Hasana.Domain.Projects;

/// <summary>The day the next Status update of a project or goal is due, and whether that day has passed.</summary>
public readonly record struct StatusDue(DateOnly DueDate, bool IsLate);
