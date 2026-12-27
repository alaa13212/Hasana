using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectSubtasks(HasanaDbContext db, ITaskRows taskRows) : IProjectSubtasks
{
    public IQueryable<TaskItem> ExpandedOf(SubtasksRequest request) => SubtasksOf(request, ExpandedIn(request));

    public async Task<IReadOnlyList<ParentTask>> ReadAsync(SubtasksRequest request, CancellationToken cancellationToken)
    {
        IQueryable<TaskHome> expanded = ExpandedIn(request);
        List<Parent> parents = await SubtasksOf(request, request.Shown)
            .GroupBy(subtask => subtask.ParentId!.Value)
            .OrderBy(own => own.Key)
            .Select(own => new Parent(own.Key, expanded.Any(home => home.TaskId == own.Key)))
            .ToListAsync(cancellationToken);
        if (parents.Count == 0)
            return [];

        ILookup<long?, TaskRow> rows = await ReadRowsAsync(SubtasksOf(request, request.Shown), request.Reader, cancellationToken);
        return parents.Select(parent => ParentOf(parent, rows[parent.ParentId].Where(row => !request.ListedIds.Contains(row.Id)).ToList())).Where(read => read.SubtaskCount > 0).ToList();
    }

    public async Task<IReadOnlyDictionary<long, string>> ReadParentNamesAsync(IQueryable<TaskHome> shown, ReadScope scope, CancellationToken cancellationToken) =>
        await shown.Join(db.Tasks.Where(scope.Tasks), home => home.Task.ParentId, parent => parent.Id, (home, parent) => new { home.TaskId, parent.Name })
            .ToDictionaryAsync(subtask => subtask.TaskId, subtask => subtask.Name, cancellationToken);

    /// <summary>The task of <paramref name="parent" /> with <paramref name="shown" />, the subtasks that show under it, folded or not, which say how many there are.</summary>
    private static ParentTask ParentOf(Parent parent, List<TaskRow> shown) => new(parent.ParentId, shown.Count, parent.IsExpanded, shown);

    /// <summary>The homes of the tasks shown whose subtasks the reader sees.</summary>
    private static IQueryable<TaskHome> ExpandedIn(SubtasksRequest request)
    {
        IReadOnlyCollection<long> ownExpandedIds = request.OwnExpandedIds;
        IReadOnlyCollection<long> ownFoldedIds = request.OwnFoldedIds;
        return request.Shown.Where(home => (home.IsExpanded || ownExpandedIds.Contains(home.TaskId)) && !ownFoldedIds.Contains(home.TaskId));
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
        return await taskRows.ReadGroupedAsync(new TaskRowsSource<TaskItem>(reader, ordered, subtask => subtask, subtask => subtask.ParentId), cancellationToken);
    }

    /// <summary>A task with subtasks to expand, and whether they show.</summary>
    private sealed record Parent(long ParentId, bool IsExpanded);
}
