using Hasana.Application.Deletion;

namespace Hasana.Infrastructure.Deletion;

/// <summary>The deleted projects and tasks, to find which of them an item belongs to.</summary>
internal sealed class DeletedContainerLookup(Dictionary<long, DeletedTaskPlace> deletedTasks, Dictionary<long, string> deletedProjects, ILookup<long, long> ancestorsOf)
{
    /// <summary>The project with <paramref name="projectId" /> while it is deleted, to restore first; else null.</summary>
    public DeletedContainer? OfProject(long projectId) =>
        deletedProjects.TryGetValue(projectId, out string? project) ? new DeletedContainer(DeletedKind.Project, project) : null;

    /// <summary>
    ///     The deleted project that owns the task, else the deleted task, or the outermost of the deleted tasks above it, to restore first;
    ///     the task itself counts when <paramref name="isTaskCounted" />. Null while none is deleted.
    /// </summary>
    public DeletedContainer? OfTask(TaskPlace place, bool isTaskCounted)
    {
        if (OfProject(place.ProjectId) is { } project)
            return project;

        HashSet<long> chain = ancestorsOf[place.TaskId].Append(place.TaskId).Where(id => id != place.TaskId || isTaskCounted).Where(deletedTasks.ContainsKey).ToHashSet();
        DeletedTaskPlace? outermost = chain.Select(id => deletedTasks[id]).FirstOrDefault(candidate => candidate.ParentId is not { } parentId || !chain.Contains(parentId));
        return outermost is null ? null : new DeletedContainer(DeletedKind.Task, outermost.Name);
    }
}
