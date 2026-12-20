using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class RelatedTaskViews(HasanaDbContext db, IVisibility visibility, ITaskAccess access) : IRelatedTaskViews
{
    public async Task<RelatedTasksView> ReadAsync(long taskId, bool canChange, CancellationToken cancellationToken)
    {
        var linked = await db.RelatedTasks.Where(link => link.TaskId == taskId && link.Related.DeletedAt == null).OrderBy(link => link.RelatedId)
            .Select(link => new { link.Id, link.RelatedId }).ToListAsync(cancellationToken);
        if (linked.Count == 0)
            return RelatedTasksView.None;

        long[] linkedIds = linked.Select(link => link.RelatedId).ToArray();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<TaskItem> readable = await db.Tasks.AsNoTracking().Include(task => task.Assignee).Include(task => task.Project).Where(scope.Tasks).Where(task => linkedIds.Contains(task.Id)).ToListAsync(cancellationToken);
        IReadOnlySet<long> removable = canChange ? new HashSet<long>() : await access.FindChangeableAsync(readable, cancellationToken);
        Dictionary<long, LinkRight> rights = linked.ToDictionary(link => link.RelatedId, link => new LinkRight(link.Id, canChange || removable.Contains(link.RelatedId)));
        IEnumerable<RelatedTaskView> open = readable.Where(task => !task.IsClosed).OrderBy(task => task.DueDate is null).ThenBy(task => task.DueDate).ThenBy(task => task.Id)
            .Select(task => ViewOf(task, rights[task.Id]));
        IEnumerable<RelatedTaskView> completed = readable.Where(task => task.IsClosed).OrderByDescending(task => task.ClosedAt).ThenBy(task => task.Id)
            .Select(task => ViewOf(task, rights[task.Id]));
        IEnumerable<RelatedTaskView> hidden = linked.Where(link => readable.All(task => task.Id != link.RelatedId)).Select(link => RelatedTaskView.Hidden(link.Id, canChange));
        return RelatedTasksView.From([.. open, .. completed, .. hidden], readable);
    }

    private static RelatedTaskView ViewOf(TaskItem task, LinkRight right) =>
        RelatedTaskView.From(task, right.LinkId) with { CanRemove = right.CanRemove };

    /// <summary>A link by its id, and whether the caller may take it off.</summary>
    private readonly record struct LinkRight(long LinkId, bool CanRemove);
}
