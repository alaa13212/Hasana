using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A project's top-level tasks counted, whoever may read them, and what its latest Status update said.</summary>
/// <param name="CompletedInWindowCount">How many tasks were closed within the Backlog completion window.</param>
/// <param name="OldestOpenCreatedAt">When the oldest open task was created; null when none is open.</param>
public readonly record struct ProjectTally(int TaskCount, int CompletedTaskCount, int CompletedInWindowCount, DateTimeOffset? OldestOpenCreatedAt, StatusUpdateValue? Status);
