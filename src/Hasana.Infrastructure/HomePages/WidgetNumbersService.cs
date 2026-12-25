using Hasana.Application.Calendar;
using Hasana.Application.HomePages;
using Hasana.Application.SignIn;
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
    ICurrentSession session,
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

    public async Task<IReadOnlyList<TeamNumbers>> GetTeamsAsync(TeamNumbersQuery query, CancellationToken cancellationToken)
    {
        long[] teamIds = query.TeamIds?.ToArray() ?? await ReadOwnTeamsAsync(cancellationToken);
        List<Team> teams = await db.Teams.AsNoTracking().Where(team => teamIds.Contains(team.Id) && team.RetiredAt == null).OrderBy(team => team.Name).ThenBy(team => team.Id).ToListAsync(cancellationToken);
        if (teams.Count == 0)
            return [];

        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        TeamNumbersReadout readout = new(await CountTasksAsync(teamIds, calendar, cancellationToken), await CountActiveProjectsAsync(teamIds, calendar.Today, cancellationToken));
        return teams.Select(team => TeamNumbers.From(team, readout)).ToList();
    }

    /// <summary>When a task was completed at the earliest to still count.</summary>
    private static DateTimeOffset CompletedSince(WorkingCalendar calendar) => calendar.StartOf(calendar.Today.AddDays(1 - NumberFilters.COMPLETED_DAYS));

    /// <summary>How many tasks each of the teams has: those assigned through it, and those with no team in its projects.</summary>
    private Task<Dictionary<long, TeamTaskCounts>> CountTasksAsync(IReadOnlyList<long> teamIds, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        DateTimeOffset since = CompletedSince(calendar);
        IQueryable<TaskItem> late = db.TasksLateOn(calendar.Today);
        IQueryable<TaskItem> inIntake = db.Tasks.Where(TaskItem.IS_IN_INTAKE);
        return db.Tasks.Where(TaskItem.IS_WORK_OF_ITS_OWN)
            .Where(task => task.ClosedAt == null || task.ClosedAt >= since)
            .Select(task => new
            {
                TeamId = task.AssigneeTeamId ?? task.Project.TeamId,
                IsOpen = task.ClosedAt == null,
                IsLate = late.Any(item => item.Id == task.Id),
                IsInIntake = inIntake.Any(item => item.Id == task.Id),
                IsUnderReview = task.Status == WorkStatus.InReview || task.Status == WorkStatus.AwaitingDecision,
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
            })
            .ToDictionaryAsync(team => team.TeamId, cancellationToken);
    }

    /// <summary>How many Delivery projects each of the teams has that are neither completed, archived nor starting after <paramref name="today" />.</summary>
    private Task<Dictionary<long, int>> CountActiveProjectsAsync(IReadOnlyList<long> teamIds, DateOnly today, CancellationToken cancellationToken) =>
        db.Projects.Where(Project.IsActive)
            .Where(project => teamIds.Contains(project.TeamId) && project.Kind == ProjectKind.Delivery && project.CompletedAt == null && (project.StartDate == null || project.StartDate <= today))
            .GroupBy(project => project.TeamId)
            .Select(team => new { TeamId = team.Key, Count = team.Count() })
            .ToDictionaryAsync(team => team.TeamId, team => team.Count, cancellationToken);

    private async Task<long[]> ReadOwnTeamsAsync(CancellationToken cancellationToken) =>
        (await db.ReadTeamTreeAsync(cancellationToken)).TeamsWith(TeamRight.WorkOnProjects, await db.ReadStandingAsync(session.RequirePersonId(), cancellationToken));
}
