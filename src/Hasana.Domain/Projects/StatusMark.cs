namespace Hasana.Domain.Projects;

/// <summary>When a project's latest Status update was posted and what it said.</summary>
public readonly record struct StatusMark(DateTimeOffset PostedAt, StatusUpdateValue Value);
