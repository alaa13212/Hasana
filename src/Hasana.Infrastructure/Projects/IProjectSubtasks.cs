using Hasana.Application.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Projects;

/// <summary>Reads the subtasks a project's Timeline shows under their parents, and the parents of those its Calendar view shows.</summary>
internal interface IProjectSubtasks
{
    /// <summary>The subtasks that show under the tasks <paramref name="request" /> shows, unread.</summary>
    IQueryable<TaskItem> ExpandedOf(SubtasksRequest request);

    /// <summary>The tasks <paramref name="request" /> shows that have subtasks to expand, with the subtasks of those expanded.</summary>
    Task<IReadOnlyList<ParentTask>> ReadAsync(SubtasksRequest request, CancellationToken cancellationToken);

    /// <summary>By the id of each subtask among the tasks <paramref name="shown" /> lists, the name of its parent; one whose parent is outside <paramref name="scope" /> is left out.</summary>
    Task<IReadOnlyDictionary<long, string>> ReadParentNamesAsync(IQueryable<TaskHome> shown, ReadScope scope, CancellationToken cancellationToken);
}
