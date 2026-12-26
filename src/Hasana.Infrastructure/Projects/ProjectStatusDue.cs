namespace Hasana.Infrastructure.Projects;

/// <summary>The day the next Status update of the project with <paramref name="ProjectId" /> is due.</summary>
internal readonly record struct ProjectStatusDue(long ProjectId, DateOnly DueDate);
