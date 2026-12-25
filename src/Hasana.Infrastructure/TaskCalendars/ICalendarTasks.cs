using Hasana.Application.TaskCalendars;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.TaskCalendars;

/// <summary>Reads tasks for the caller as the calendars across projects show them.</summary>
internal interface ICalendarTasks
{
    /// <summary>Those of <paramref name="tasks" /> the caller may read, by task id.</summary>
    Task<IReadOnlyDictionary<long, CalendarTaskView>> ReadAsync(IQueryable<TaskItem> tasks, CancellationToken cancellationToken);
}
