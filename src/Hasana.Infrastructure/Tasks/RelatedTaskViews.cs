using Hasana.Application.Calendar;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class RelatedTaskViews(HasanaDbContext db, IVisibility visibility, ITaskAccess access, IWorkingCalendarService calendar, TimeProvider clock) : IRelatedTaskViews
{
    public async Task<RelatedTasksView> ReadAsync(long taskId, bool canChange, CancellationToken cancellationToken)
    {
        var linked = await db.RelatedTasks.Where(link => link.TaskId == taskId && link.Related.DeletedAt == null).OrderBy(link => link.RelatedId)
            .Select(link => new { link.Id, link.RelatedId }).ToListAsync(cancellationToken);
        if (linked.Count == 0)
            return RelatedTasksView.None;

        long[] linkedIds = linked.Select(link => link.RelatedId).ToArray();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> shown = db.Tasks.AsNoTracking().Where(scope.Tasks).Where(task => linkedIds.Contains(task.Id));
        List<TaskItem> readable = await shown.Include(task => task.Assignee).ToListAsync(cancellationToken);
        IReadOnlySet<long> removable = canChange ? new HashSet<long>() : await access.FindChangeableAsync(shown, cancellationToken);
        DateOnly today = (await calendar.ReadCalendarAsync(clock, cancellationToken)).Today;
        HashSet<long> late = await db.TasksLateOn(today).Where(scope.Tasks).Where(task => linkedIds.Contains(task.Id)).Select(task => task.Id).ToHashSetAsync(cancellationToken);
        Dictionary<long, RelatedTaskLink> links = linked.ToDictionary(link => link.RelatedId, link => new RelatedTaskLink(link.Id, canChange || removable.Contains(link.RelatedId), late.Contains(link.RelatedId)));
        IEnumerable<RelatedTaskView> open = readable.Where(task => !task.IsClosed).OrderBy(task => task.DueDate is null).ThenBy(task => task.DueDate).ThenBy(task => task.Id)
            .Select(task => RelatedTaskView.From(task, links[task.Id]));
        IEnumerable<RelatedTaskView> completed = readable.Where(task => task.IsClosed).OrderByDescending(task => task.ClosedAt).ThenBy(task => task.Id)
            .Select(task => RelatedTaskView.From(task, links[task.Id]));
        IEnumerable<RelatedTaskView> hidden = linked.Where(link => readable.All(task => task.Id != link.RelatedId)).Select(link => RelatedTaskView.Hidden(new RelatedTaskLink(link.Id, canChange)));
        return RelatedTasksView.From([.. open, .. completed, .. hidden], readable);
    }
}
