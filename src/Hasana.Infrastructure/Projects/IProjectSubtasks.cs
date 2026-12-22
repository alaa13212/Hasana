using Hasana.Application.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Projects;

/// <summary>Reads the subtasks a project's Timeline shows under their parents.</summary>
internal interface IProjectSubtasks
{
    /// <summary>The subtasks that show under the tasks <paramref name="request" /> shows, unread.</summary>
    IQueryable<TaskItem> ExpandedOf(SubtasksRequest request);

    /// <summary>The tasks <paramref name="request" /> shows that have subtasks to expand, with the subtasks of those expanded.</summary>
    Task<IReadOnlyList<ParentTask>> ReadAsync(SubtasksRequest request, CancellationToken cancellationToken);
}
