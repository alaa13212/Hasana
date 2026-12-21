using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A project's top-level tasks counted, whoever may read them, and what its latest Status update said.</summary>
public readonly record struct ProjectTally(int TaskCount, int CompletedTaskCount, StatusUpdateValue? Status);
