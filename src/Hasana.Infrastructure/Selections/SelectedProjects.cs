using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Selections;

/// <summary>The projects of the tasks of a Selection.</summary>
/// <param name="Tasks">The tasks.</param> <param name="Homes">The places the tasks have of their own, in projects the caller may not read too.</param>
internal sealed record SelectedProjects(SelectedTasks Tasks, IReadOnlyList<TaskHome> Homes)
{
    /// <summary>The ids of the tasks each project the caller may read lists, also through a task above, by the project's id.</summary>
    public required IReadOnlyDictionary<long, IReadOnlySet<long>> Listed { get; init; }

    /// <summary>The ids of those projects that the caller works on.</summary>
    public required IReadOnlySet<long> WorkedIds { get; init; }

    /// <summary>The ids of the projects that list every task.</summary>
    public IReadOnlyList<long> SharedIds => Listed.Where(project => Tasks.Ids.All(project.Value.Contains)).Select(project => project.Key).ToList();

    /// <summary>How the tasks stand in each project, by its id.</summary>
    public IReadOnlyList<SelectionProject> ListStanding() =>
        Listed.Keys.Order().Select(projectId => new SelectionProject(projectId, Tasks.BlockingBy(task => RefusalToMove(task, projectId)), Tasks.BlockingBy(task => RefusalToRemove(task, projectId)))).ToList();

    /// <summary>Whether the project lists the task.</summary>
    public bool IsListed(long taskId, long projectId) => Listed.TryGetValue(projectId, out IReadOnlySet<long>? taskIds) && taskIds.Contains(taskId);

    /// <summary>The place the task has of its own in the project; null for none.</summary>
    public TaskHome? HomeOf(long taskId, long projectId) => Homes.FirstOrDefault(home => home.TaskId == taskId && home.ProjectId == projectId);

    /// <summary>Refuses with <see cref="Refusal.InheritsProject" /> a task that is in the project only through a task above it.</summary>
    public void RefuseInherited(long taskId, long projectId)
    {
        if (IsInherited(taskId, projectId))
            throw new RefusedException(Refusal.InheritsProject);
    }

    /// <summary>Why the task has no place of its own in the project that can change; null when it has one.</summary>
    public Refusal? RefusalOfPlace(TaskItem task, long projectId) =>
        IsInherited(task.Id, projectId) ? Refusal.InheritsProject
        : HomeOf(task.Id, projectId) is null ? Refusal.TaskNotInProject
        : null;

    /// <summary>Whether the task is in the project only through a task above it.</summary>
    private bool IsInherited(long taskId, long projectId) => IsListed(taskId, projectId) && HomeOf(taskId, projectId) is null;

    private Refusal? RefusalToMove(TaskItem task, long projectId) =>
        !WorkedIds.Contains(projectId) ? Refusal.ProjectChangeNotAllowed
        : RefusalOfPlace(task, projectId);

    private Refusal? RefusalToRemove(TaskItem task, long projectId)
    {
        if (!IsListed(task.Id, projectId))
            return null;

        return RefusalToMove(task, projectId) ?? (task.ParentId is null && Homes.Count(home => home.TaskId == task.Id) == 1 ? Refusal.TaskNeedsAHome : null);
    }
}
