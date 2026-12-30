using Hasana.Application.Calendar;
using Hasana.Application.HomePages;
using Hasana.Application.Visibility;
using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.MyWork;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.HomePages;

internal sealed class WidgetNumbersService(
    HasanaDbContext db,
    IWidgetTeams widgetTeams,
    IVisibility visibility,
    IOwedAnswers owedAnswers,
    IWorkingCalendarService calendars,
    TimeProvider clock) : IWidgetNumbersService
{
    public async Task<MyNumbers> GetMineAsync(CancellationToken cancellationToken)
    {
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        DateTimeOffset since = CompletedSince(calendar);
        IQueryable<OwedAnswer> asked = await owedAnswers.QueryAsync(scope.PersonId, cancellationToken);
        IQueryable<OwedAnswer> owed = asked.Where(answer => db.Tasks.Where(scope.Tasks).Any(task => task.Id == answer.TaskId));
        IQueryable<TaskItem> waiting = Mine(db.Tasks).Where(TaskWaits.IS_WAITING_ON_OTHERS).Where(task => !asked.Any(answer => answer.TaskId == task.Id));
        return MyNumbers.From(new MyNumbersReadout
        {
            Open = await Mine(db.Tasks).CountAsync(task => task.ClosedAt == null, cancellationToken),
            Late = await Mine(db.TasksLateOn(calendar.Today)).CountAsync(cancellationToken),
            Completed = await Mine(db.Tasks).CountAsync(task => task.ClosedAt >= since, cancellationToken),
            Owed = await owed.CountAsync(cancellationToken),
            Waiting = await waiting.CountAsync(cancellationToken),
        });

        IQueryable<TaskItem> Mine(IQueryable<TaskItem> tasks) => tasks.Where(task => task.AssigneeId == scope.PersonId);
    }

    public async Task<IReadOnlyList<TeamNumbers>> GetTeamsAsync(WidgetTeamsQuery query, CancellationToken cancellationToken)
    {
        IReadOnlyList<Team> teams = await widgetTeams.ReadAsync(query, cancellationToken);
        if (teams.Count == 0)
            return [];

        long[] teamIds = teams.Select(team => team.Id).ToArray();
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Counting counting = new(teamIds, calendar, scope);
        TeamNumbersReadout readout = new(await CountTasksAsync(counting, cancellationToken), await CountActiveProjectsAsync(counting, cancellationToken));
        return teams.Select(team => TeamNumbers.From(team, readout)).ToList();
    }

    /// <summary>When a task was completed at the earliest to still count.</summary>
    private static DateTimeOffset CompletedSince(WorkingCalendar calendar) => calendar.StartOf(calendar.Today.AddDays(1 - NumberFilters.COMPLETED_DAYS));

    /// <summary>How many tasks each of the teams has: those assigned through it, and those with no team in its projects.</summary>
    private Task<Dictionary<long, TeamTaskCounts>> CountTasksAsync(Counting counting, CancellationToken cancellationToken)
    {
        long[] teamIds = counting.TeamIds;
        DateTimeOffset since = CompletedSince(counting.Calendar);
        IQueryable<TaskItem> readable = db.Tasks.Where(counting.Scope.Tasks);
        IQueryable<TaskItem> inIntake = db.Tasks.Where(TaskItem.IS_IN_INTAKE);
        return db.Tasks.Where(TaskItem.IS_WORK_OF_ITS_OWN)
            .Where(task => task.ClosedAt == null || task.ClosedAt >= since)
            .SelectTested(db.IsLateOn(counting.Calendar.Today), (task, isLate) => new
            {
                TeamId = task.AssigneeTeamId ?? task.Project.TeamId,
                IsOpen = task.ClosedAt == null,
                IsLate = isLate,
                IsInIntake = inIntake.Any(item => item.Id == task.Id),
                IsUnderReview = task.Status == WorkStatus.InReview || task.Status == WorkStatus.AwaitingDecision,
                IsReadable = readable.Any(item => item.Id == task.Id),
            })
            .Where(task => teamIds.Contains(task.TeamId))
            .GroupBy(task => task.TeamId)
            .Select(team => new TeamTaskCounts
            {
                TeamId = team.Key,
                Open = team.Count(task => task.IsOpen),
                Late = team.Count(task => task.IsLate),
                Completed = team.Count(task => !task.IsOpen),
                InIntake = team.Count(task => task.IsInIntake),
                UnderReview = team.Count(task => task.IsUnderReview),
                Hidden = team.Count(task => !task.IsReadable),
            })
            .ToDictionaryAsync(team => team.TeamId, cancellationToken);
    }

    /// <summary>How many Delivery projects each of the teams has that are neither completed, archived nor starting after today.</summary>
    private Task<Dictionary<long, TeamProjectCounts>> CountActiveProjectsAsync(Counting counting, CancellationToken cancellationToken)
    {
        long[] teamIds = counting.TeamIds;
        DateOnly today = counting.Calendar.Today;
        IQueryable<Project> readable = db.Projects.Where(counting.Scope.Projects);
        return db.Projects.Where(Project.IsActive)
            .Where(project => teamIds.Contains(project.TeamId) && project.Kind == ProjectKind.Delivery && project.CompletedAt == null && (project.StartDate == null || project.StartDate <= today))
            .Select(project => new { project.TeamId, IsReadable = readable.Any(own => own.Id == project.Id) })
            .GroupBy(project => project.TeamId)
            .Select(team => new TeamProjectCounts { TeamId = team.Key, Active = team.Count(), Hidden = team.Count(project => !project.IsReadable) })
            .ToDictionaryAsync(team => team.TeamId, cancellationToken);
    }

    /// <summary>The teams whose work is counted, the calendar that dates it and what the reader may read.</summary>
    private readonly record struct Counting(long[] TeamIds, WorkingCalendar Calendar, ReadScope Scope);
}
