using Hasana.Application.Calendar;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Application.Workload;
using Hasana.Domain.Calendar;
using Hasana.Domain.Capacity;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Workload;

internal sealed class WorkloadService(HasanaDbContext db, IVisibility visibility, IWorkingCalendarService calendars, ICurrentSession session, TimeProvider clock) : IWorkloadService
{
    public async Task<TeamWorkload> GetTeamAsync(TeamWorkloadQuery query, CancellationToken cancellationToken)
    {
        List<Team> teams = await db.Teams.AsNoTracking().OrderBy(team => team.Name).ThenBy(team => team.Id).ToListAsync(cancellationToken);
        TeamTree tree = new(teams.Select(team => team.ToNode()));
        if (!tree.Contains(query.TeamId))
            throw new RefusedException(Refusal.UnknownTeam);

        WorkspaceStanding standing = await db.ReadStandingAsync(session.RequirePersonId(), cancellationToken);
        if (!tree.RightsIn(query.TeamId, standing).Has(TeamRight.SeeWorkload))
            throw new RefusedException(Refusal.WorkloadNotAllowed);

        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        DateOnly[] weekStarts = WeekStarts(calendar, query);
        Team top = teams.Single(team => team.Id == query.TeamId);
        List<Team> shown = teams.InTreeOrder(top).ToList();
        long[] teamIds = shown.Select(team => team.Id).ToArray();
        List<TeamMembership> memberships = await db.TeamMemberships.AsNoTracking()
            .Include(membership => membership.Person)
            .Where(membership => teamIds.Contains(membership.TeamId) && membership.Role != TeamRole.Guest && membership.Person.DeactivatedAt == null)
            .ToListAsync(cancellationToken);
        long[] personIds = memberships.Select(membership => membership.PersonId).Distinct().ToArray();
        ILookup<long, WorkloadTask> tasks = await ReadTasksAsync(new TaskWindow(teamIds, personIds, weekStarts[0], weekStarts[^1].AddDays(WorkingCalendar.DAYS_IN_WEEK - 1)), cancellationToken);
        Dictionary<long, decimal> capacities = await ReadCapacitiesAsync(personIds, cancellationToken);
        decimal fallback = await db.WeeklyCapacityDefaults.AsNoTracking()
            .Where(capacity => capacity.Kind == WeeklyCapacityMeasureKind.TaskCount)
            .Select(capacity => (decimal?)capacity.Value)
            .SingleOrDefaultAsync(cancellationToken) ?? WeeklyCapacityMeasure.DEFAULT_TASK_COUNT;

        ILookup<long, TeamMembership> byTeam = memberships.ToLookup(membership => membership.TeamId);
        List<WorkloadGroup> groups = shown.Select(team => new WorkloadGroup(team.Id, team.Name, byTeam[team.Id]
            .OrderBy(membership => membership.Person.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(membership => membership.PersonId)
            .Select(membership =>
            {
                List<WorkloadTask> own = tasks[membership.PersonId].ToList();
                return new WorkloadMember(PersonSummary.From(membership.Person), capacities.GetValueOrDefault(membership.PersonId, fallback),
                    weekStarts.Select(start => WorkloadWeek.From(start, own)).ToList(), own);
            })
            .ToList())).ToList();
        return new TeamWorkload(top.Id, top.Name, weekStarts, calendar.StartOfWeek(calendar.Today), groups);
    }

    /// <summary>The first day of every week the query asks for.</summary>
    private static DateOnly[] WeekStarts(WorkingCalendar calendar, TeamWorkloadQuery query)
    {
        DateOnly day = query.From ?? calendar.Today;
        int margin = (TeamWorkloadQuery.MAX_WEEKS + 1) * WorkingCalendar.DAYS_IN_WEEK;
        if (query.Weeks is < 1 or > TeamWorkloadQuery.MAX_WEEKS || day.DayNumber < margin || day.DayNumber > DateOnly.MaxValue.DayNumber - margin)
            throw new RefusedException(Refusal.InvalidWorkloadRange);

        DateOnly first = calendar.StartOfWeek(day);
        return Enumerable.Range(0, query.Weeks).Select(week => first.AddDays(week * WorkingCalendar.DAYS_IN_WEEK)).ToArray();
    }

    /// <summary>The open, dated tasks of the window's people that span it, by assignee.</summary>
    private async Task<ILookup<long, WorkloadTask>> ReadTasksAsync(TaskWindow window, CancellationToken cancellationToken)
    {
        long[] teamIds = window.TeamIds;
        long[] personIds = window.PersonIds;
        DateOnly from = window.From;
        DateOnly to = window.To;
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> counted = db.Tasks.AsNoTracking().Where(task => task.ClosedAt == null && task.AssigneeId != null && personIds.Contains(task.AssigneeId.Value)
                                                                             && task.DueDate >= from && (task.StartDate ?? task.DueDate) <= to);
        HashSet<long> readable = await counted.Where(scope.Tasks).Select(task => task.Id).ToHashSetAsync(cancellationToken);
        HashSet<long> inView = await counted
            .Where(task => db.TaskHomes.Any(home => teamIds.Contains(home.Project.TeamId)
                                                    && (home.TaskId == task.Id || db.TaskAncestors.Any(above => above.TaskId == task.Id && above.AncestorId == home.TaskId))))
            .Select(task => task.Id)
            .ToHashSetAsync(cancellationToken);
        var rows = await counted
            .OrderBy(task => task.StartDate ?? task.DueDate).ThenBy(task => task.DueDate).ThenBy(task => task.Id)
            .Select(task => new { task.Id, task.Name, AssigneeId = task.AssigneeId!.Value, task.StartDate, DueDate = task.DueDate!.Value })
            .ToListAsync(cancellationToken);
        return rows.ToLookup(row => row.AssigneeId, row => readable.Contains(row.Id)
            ? new WorkloadTask(row.Id, row.Name, row.StartDate ?? row.DueDate, row.DueDate, inView.Contains(row.Id) ? WorkloadTaskKind.InView : WorkloadTaskKind.Other)
            : new WorkloadTask(null, null, row.StartDate ?? row.DueDate, row.DueDate, WorkloadTaskKind.Private));
    }

    /// <summary>The task count overrides of the people who have one.</summary>
    private Task<Dictionary<long, decimal>> ReadCapacitiesAsync(long[] personIds, CancellationToken cancellationToken) =>
        db.WeeklyCapacityOverrides.AsNoTracking()
            .Where(capacity => capacity.Kind == WeeklyCapacityMeasureKind.TaskCount && personIds.Contains(capacity.PersonId))
            .ToDictionaryAsync(capacity => capacity.PersonId, capacity => capacity.Value, cancellationToken);

    /// <summary>Whose tasks between which days are read, and which teams' projects are in view.</summary>
    private sealed record TaskWindow(long[] TeamIds, long[] PersonIds, DateOnly From, DateOnly To);
}
