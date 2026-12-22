namespace Hasana.Domain.Projects;

/// <summary>When a project's latest Status update was posted, what it said and whether it came from Asana.</summary>
public readonly record struct StatusMark(DateTimeOffset PostedAt, StatusUpdateValue Value, bool IsImported = false);
