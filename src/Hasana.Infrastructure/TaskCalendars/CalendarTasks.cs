using Hasana.Application.Calendar;
using Hasana.Application.TaskCalendars;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Shifting;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.TaskCalendars;

internal sealed class CalendarTasks(HasanaDbContext db, IVisibility visibility, ITaskRows rows, ITaskAccess access, IDependencyConflicts conflicts, IWorkingCalendarService calendars, TimeProvider clock) : ICalendarTasks
{
    public async Task<IReadOnlyDictionary<long, CalendarTaskView>> ReadAsync(IQueryable<TaskItem> tasks, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> readable = db.Tasks.Where(scope.Tasks);
        long[] ids = await tasks.Where(scope.Tasks).Select(task => task.Id).ToArrayAsync(cancellationToken);
        if (ids.Length == 0)
            return new Dictionary<long, CalendarTaskView>();

        IQueryable<TaskItem> shown = db.Tasks.Where(task => ids.Contains(task.Id));
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        Dictionary<long, TaskPage> pages = (await db.ReadTaskPagesAsync(scope, ids, cancellationToken)).ToDictionary(page => page.Id);
        Dictionary<long, string> parentNames = await (
                from task in shown
                join parent in readable on task.ParentId equals parent.Id
                select new { task.Id, parent.Name })
            .ToDictionaryAsync(named => named.Id, named => named.Name, cancellationToken);
        Dictionary<long, TaskDateRights> dateRights = (await access.ReadDateRightsAsync(shown, null, cancellationToken)).ToDictionary(right => right.TaskId);
        IReadOnlySet<long> changeable = await access.FindChangeableAsync(shown, cancellationToken);
        IQueryable<Dependency> links = db.Dependencies.Where(link => ids.Contains(link.BlockedTaskId) && readable.Any(task => task.Id == link.BlockingTaskId));
        HashSet<long> inConflict = (await conflicts.ReadLinesAsync(links, cancellationToken)).Where(line => line.IsInConflict).Select(line => line.BlockedTaskId).ToHashSet();
        List<TaskRow> read = await rows.ReadRowsAsync(shown, calendar.Today, cancellationToken);
        return read.ToDictionary(row => row.Id, row => CalendarTaskView.From(row, ReadoutOf(row.Id)));

        CalendarTaskReadout ReadoutOf(long taskId)
        {
            TaskPage? page = pages.GetValueOrDefault(taskId);
            return new CalendarTaskReadout(page?.PageProjectId, page?.PageProjectName, parentNames.GetValueOrDefault(taskId), dateRights.GetValueOrDefault(taskId), changeable.Contains(taskId), inConflict.Contains(taskId));
        }
    }
}
