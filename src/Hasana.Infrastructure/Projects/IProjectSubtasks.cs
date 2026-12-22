using Hasana.Application.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Reads the subtasks a project's Timeline shows under their parents.</summary>
internal interface IProjectSubtasks
{
    /// <summary>The dated tasks <paramref name="request" /> shows that have subtasks to expand, with the subtasks of those expanded.</summary>
    Task<IReadOnlyList<ParentTask>> ReadAsync(SubtasksRequest request, CancellationToken cancellationToken);
}
