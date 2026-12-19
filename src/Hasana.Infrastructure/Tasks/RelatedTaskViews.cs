using Hasana.Application.People;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class RelatedTaskViews(HasanaDbContext db, IVisibility visibility) : IRelatedTaskViews
{
    public async Task<RelatedTasksView> ReadAsync(long taskId, bool canChange, CancellationToken cancellationToken)
    {
        long[] linked = await db.RelatedTasks.Where(link => link.TaskId == taskId && link.Related.DeletedAt == null).Select(link => link.RelatedId).ToArrayAsync(cancellationToken);
        if (linked.Length == 0)
            return RelatedTasksView.None;

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<TaskItem> readable = await db.Tasks.AsNoTracking().Include(task => task.Assignee).Where(scope.Tasks).Where(task => linked.Contains(task.Id)).ToListAsync(cancellationToken);
        IEnumerable<RelatedTaskView> open = readable.Where(task => !task.IsClosed).OrderBy(task => task.DueDate is null).ThenBy(task => task.DueDate).ThenBy(task => task.Id).Select(ViewOf);
        IEnumerable<RelatedTaskView> completed = readable.Where(task => task.IsClosed).OrderByDescending(task => task.ClosedAt).ThenBy(task => task.Id).Select(ViewOf);
        IEnumerable<RelatedTaskView> hidden = linked.Except(readable.Select(task => task.Id)).Order().Select(id => new RelatedTaskView(canChange ? id : null, null));
        return new RelatedTasksView([.. open, .. completed, .. hidden], readable.Count(task => task.IsClosed), readable.Count);
    }

    private static RelatedTaskView ViewOf(TaskItem task) =>
        new(task.Id, task.Name, task.Status, task.PendingTypeName, task.DueDate, task.Assignee is null ? null : PersonSummary.From(task.Assignee));
}
