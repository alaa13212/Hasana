using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectSubtasks(HasanaDbContext db, ITaskRows taskRows) : IProjectSubtasks
{
    public async Task<IReadOnlyList<ParentTask>> ReadAsync(SubtasksRequest request, CancellationToken cancellationToken)
    {
        IQueryable<TaskHome> dated = request.Shown.Where(home => home.Task.DueDate != null);
        IQueryable<TaskItem> subtasks = SubtasksOf(request, dated);
        List<Count> counts = await subtasks.GroupBy(subtask => subtask.ParentId!.Value).Select(own => new Count(own.Key, own.Count())).ToListAsync(cancellationToken);
        if (counts.Count == 0)
            return [];

        HashSet<long> expanded = (await dated.Where(home => home.IsExpanded).Select(home => home.TaskId).ToListAsync(cancellationToken)).ToHashSet();
        expanded.UnionWith(request.OwnExpandedIds);
        expanded.ExceptWith(request.OwnFoldedIds);
        expanded.IntersectWith(counts.Select(count => count.ParentId));
        ILookup<long?, TaskRow> rows = await ReadRowsAsync(subtasks.Where(subtask => expanded.Contains(subtask.ParentId!.Value)), request.Reader, cancellationToken);
        return counts.OrderBy(count => count.ParentId).Select(count => new ParentTask(count.ParentId, count.Subtasks, expanded.Contains(count.ParentId), rows[count.ParentId].ToList())).ToList();
    }

    /// <summary>The subtasks the reader may read of the tasks in <paramref name="parents" /> that the project does not list itself, open ones alone when it shows no others.</summary>
    private IQueryable<TaskItem> SubtasksOf(SubtasksRequest request, IQueryable<TaskHome> parents)
    {
        long projectId = request.ProjectId;
        IQueryable<TaskItem> subtasks = db.Tasks.AsNoTracking().Where(request.Reader.Scope.Tasks)
            .Where(task => parents.Any(home => home.TaskId == task.ParentId) && !task.Homes.Any(home => home.ProjectId == projectId));
        return request.IsOpenOnly ? subtasks.Where(task => task.ClosedAt == null) : subtasks;
    }

    /// <summary>The rows of <paramref name="subtasks" /> by their parent, each parent's in the order of its own list: those in no section first, then its sections in turn.</summary>
    private async Task<ILookup<long?, TaskRow>> ReadRowsAsync(IQueryable<TaskItem> subtasks, TaskRowsReader reader, CancellationToken cancellationToken)
    {
        IOrderedQueryable<TaskItem> ordered = subtasks.OrderBy(subtask => subtask.SectionId != null)
            .ThenBy(subtask => subtask.Section!.Position)
            .ThenBy(subtask => subtask.SectionId)
            .ThenBy(subtask => subtask.Position)
            .ThenBy(subtask => subtask.Id);
        return await taskRows.ReadBySectionAsync(new TaskRowsSource<TaskItem>(reader, ordered, subtask => subtask, subtask => subtask.ParentId), cancellationToken);
    }

    /// <summary>How many subtasks a task has to expand.</summary>
    private sealed record Count(long ParentId, int Subtasks);
}
