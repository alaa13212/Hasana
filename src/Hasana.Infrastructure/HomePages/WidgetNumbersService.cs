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
        return new MyNumbers(
            await Mine(db.Tasks).CountAsync(task => task.ClosedAt == null, cancellationToken),
            await Mine(db.TasksLateOn(calendar.Today)).CountAsync(cancellationToken),
            await Mine(db.Tasks).CountAsync(task => task.ClosedAt >= since, cancellationToken),
            await owed.CountAsync(cancellationToken),
            await waiting.CountAsync(cancellationToken));

        IQueryable<TaskItem> Mine(IQueryable<TaskItem> tasks) => tasks.Where(task => task.AssigneeId == scope.PersonId);
    }

    public async Task<IReadOnlyList<TeamNumbers>> GetTeamsAsync(TeamNumbersQuery query, CancellationToken cancellationToken)
    {
        long[] teamIds = query.TeamIds?.ToArray() ?? await ReadOwnTeamsAsync(cancellationToken);
        List<Team> teams = await db.Teams.AsNoTracking().Where(team => teamIds.Contains(team.Id)).OrderBy(team => team.Name).ThenBy(team => team.Id).ToListAsync(cancellationToken);
        if (teams.Count == 0)
            return [];

        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        DateTimeOffset since = CompletedSince(calendar);
        TeamNumbersReadout readout = new(
            await CountTasksAsync(db.Tasks.Where(task => task.ClosedAt == null)),
            await CountTasksAsync(db.TasksLateOn(calendar.Today)),
            await CountTasksAsync(db.Tasks.Where(task => task.ClosedAt >= since)),
            await CountTasksAsync(db.Tasks.Where(TaskItem.IS_IN_INTAKE)),
            await CountTasksAsync(db.Tasks.Where(task => task.Status == WorkStatus.InReview || task.Status == WorkStatus.AwaitingDecision)),
            await CountActiveProjectsAsync(teamIds, calendar.Today, cancellationToken));
        return teams.Select(team => TeamNumbers.From(team, readout)).ToList();

        // How many of the tasks each team has: a task with no team is the owning project's, and a subtask counts only for another assignee than its parent's.
        Task<Dictionary<long, int>> CountTasksAsync(IQueryable<TaskItem> tasks) =>
            tasks.Where(task => task.ParentId == null || (task.AssigneeId != null && task.AssigneeId != task.Parent!.AssigneeId))
                .Select(task => task.AssigneeTeamId ?? task.Project.TeamId)
                .Where(teamId => teamIds.Contains(teamId))
                .GroupBy(teamId => teamId)
                .Select(team => new { TeamId = team.Key, Count = team.Count() })
                .ToDictionaryAsync(team => team.TeamId, team => team.Count, cancellationToken);
    }

    /// <summary>When a task was completed at the earliest to still count.</summary>
    private static DateTimeOffset CompletedSince(WorkingCalendar calendar) => calendar.StartOf(calendar.Today.AddDays(1 - NumberFilters.COMPLETED_DAYS));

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
