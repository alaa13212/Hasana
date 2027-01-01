using System.Linq.Expressions;
using Hasana.Application.Calendar;
using Hasana.Application.Filtering;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.TaskCalendars;
using Hasana.Application.Visibility;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Filtering;
using Hasana.Infrastructure.MyWork;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.TaskCalendars;

internal sealed class TaskCalendarService(
    HasanaDbContext db,
    IVisibility visibility,
    ITaskFiltering filtering,
    ICalendarTasks calendarTasks,
    IOwedAnswers owedAnswers,
    IMyTaskOrder myOrder,
    ITaskHands hands,
    IProjectAccess access,
    IWorkingCalendarService calendars,
    TimeProvider clock) : ITaskCalendarService
{
    public async Task<MyCalendar> GetMineAsync(CalendarQuery query, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> passing = await PassingAsync(query, cancellationToken);
        IReadOnlyDictionary<long, CalendarTaskView> mine = await calendarTasks.ReadAsync(ShownIn(passing.Where(task => task.AssigneeId == scope.PersonId), query), cancellationToken);
        Dictionary<long, int> places = (await myOrder.ReadOrderAsync(cancellationToken)).Index().ToDictionary(place => place.Item, place => place.Index);
        return new MyCalendar(
            mine.Values.OrderBy(shown => places.GetValueOrDefault(shown.Task.Id, int.MaxValue)).ThenBy(shown => shown.Task.DueDate).ThenBy(shown => shown.Task.Id).ToList(),
            await ReadOwedAsync(passing, query, cancellationToken));
    }

    public async Task<IReadOnlyList<CalendarTaskView>> GetOfTeamAsync(long teamId, CalendarQuery query, CancellationToken cancellationToken)
    {
        IReadOnlyList<long> teamIds = (await db.ReadTeamSubtreeAsync(teamId, cancellationToken)).Ids;
        IQueryable<TaskItem> passing = await PassingAsync(query, cancellationToken);
        IReadOnlyDictionary<long, CalendarTaskView> shown = await calendarTasks.ReadAsync(ShownIn(passing.Where(task => teamIds.Contains(task.AssigneeTeamId!.Value)), query), cancellationToken);
        return shown.Values.OrderBy(item => item.Task.DueDate is null).ThenBy(item => item.Task.DueDate).ThenBy(item => item.Task.Id).ToList();
    }

    public async Task<IReadOnlyList<ProjectChoice>> GetProjectsTakingOwnAsync(CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IReadOnlySet<long> teamIds = await access.WorkedAmongAsync(await hands.ListTeamsTakingCallerAsync(cancellationToken), cancellationToken);
        return await db.Projects.AsNoTracking().Where(Project.IsActive).Where(scope.Projects).Where(project => teamIds.Contains(project.TeamId))
            .OrderBy(project => project.Name).ThenBy(project => project.Id)
            .Select(ProjectChoice.FROM_PROJECT)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Those of <paramref name="tasks" /> whose dates touch the days <paramref name="query" /> names, and the open ones with no date.</summary>
    private static IQueryable<TaskItem> ShownIn(IQueryable<TaskItem> tasks, CalendarQuery query) =>
        tasks.Where(task => task.DueDate == null ? task.ClosedAt == null : task.DueDate >= query.From && (task.StartDate ?? task.DueDate) <= query.To);

    /// <summary>The tasks the caller may read that <paramref name="query" /> lets through, whatever their dates.</summary>
    private async Task<IQueryable<TaskItem>> PassingAsync(CalendarQuery query, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> tasks = db.Tasks.Where(scope.Tasks);
        if (await filtering.CompileAsync(new FilterRequest(query.Where, scope), cancellationToken) is { } passes)
            tasks = tasks.Where(passes);

        TaskFilter chosen = query.IsOpenOnly ? TaskFilter.Incomplete : TaskFilter.All;
        return AskedCompletion.Applied(chosen, query.Where) == TaskFilter.Incomplete ? tasks.Where(task => task.ClosedAt == null) : tasks;
    }

    /// <summary>The reviews and decisions the caller owes on the open tasks of <paramref name="passing" /> by a day <paramref name="query" /> names, those of one kind, task and day together.</summary>
    private async Task<IReadOnlyList<OwedOnDay>> ReadOwedAsync(IQueryable<TaskItem> passing, CalendarQuery query, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> open = passing.Where(task => task.ClosedAt == null);
        Expression<Func<OwedAnswer, bool>> isShown = answer => answer.Kind != OwedKind.WizardRound && answer.DueDate >= query.From && answer.DueDate <= query.To;
        IQueryable<OwedAnswer> owedOnDays = (await owedAnswers.QueryAsync(scope.PersonId, cancellationToken)).Where(isShown);
        List<OwedAnswer> answers = await owedOnDays.Where(answer => open.Any(task => task.Id == answer.TaskId)).ToListAsync(cancellationToken);
        IReadOnlyDictionary<long, CalendarTaskView> tasks = await calendarTasks.ReadAsync(open.Where(task => owedOnDays.Any(answer => answer.TaskId == task.Id)), cancellationToken);
        DateOnly today = (await calendars.ReadCalendarAsync(clock, cancellationToken)).Today;
        return answers.Where(answer => tasks.ContainsKey(answer.TaskId))
            .GroupBy(answer => (answer.DueDate, answer.TaskId, answer.Kind))
            .OrderBy(owed => owed.Key)
            .Select(owed => OwedOnDay.From(tasks[owed.Key.TaskId], new OwedOnDayReadout(new OwedOfKind(owed.Key.Kind, owed.Count(), owed.Key.DueDate), today)))
            .ToList();
    }
}
