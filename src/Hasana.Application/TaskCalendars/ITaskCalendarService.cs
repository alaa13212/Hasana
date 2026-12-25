using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.TaskCalendars;

/// <summary>The calendars that show tasks of any project the caller may read.</summary>
[RemoteService]
public interface ITaskCalendarService
{
    /// <summary>
    ///     The tasks assigned to the caller whose dates touch the days <paramref name="query" /> names, their open tasks with no date, and the reviews and decisions they
    ///     owe on open tasks by one of those days. Refuses with <see cref="Refusal.InvalidFilter" />.
    /// </summary>
    Task<MyCalendar> GetMineAsync(CalendarQuery query, CancellationToken cancellationToken);

    /// <summary>
    ///     The tasks the caller may read whose Assignee team is the team with <paramref name="teamId" /> or one below it: those whose dates touch the days <paramref name="query" /> names, by Due date,
    ///     then the open ones with no date. Refuses with <see cref="Refusal.UnknownTeam" /> or <see cref="Refusal.InvalidFilter" />.
    /// </summary>
    Task<IReadOnlyList<CalendarTaskView>> GetOfTeamAsync(long teamId, CalendarQuery query, CancellationToken cancellationToken);

    /// <summary>The projects, by name, that are not archived and where the caller may add a task that is their own from the start.</summary>
    Task<IReadOnlyList<ProjectChoice>> GetProjectsTakingOwnAsync(CancellationToken cancellationToken);
}
