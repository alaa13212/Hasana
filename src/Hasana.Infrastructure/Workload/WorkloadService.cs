using Hasana.Application.Calendar;
using Hasana.Application.Capacity;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Application.Workload;
using Hasana.Domain.Calendar;
using Hasana.Domain.Capacity;
using Hasana.Domain.Projects;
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
        TeamSubtree shown = await db.ReadTeamSubtreeAsync(query.TeamId, cancellationToken);
        WorkspaceStanding standing = await db.ReadStandingAsync(session.RequirePersonId(), cancellationToken);
        if (!shown.Tree.RightsIn(query.TeamId, standing).Has(TeamRight.SeeWorkload))
            throw new RefusedException(Refusal.WorkloadNotAllowed);

        CalendarSettings settings = await calendars.GetCalendarSettingsAsync(cancellationToken);
        WorkingCalendar calendar = new(settings, clock);
        DateOnly[] weekStarts = WeekStarts(calendar, query);
        long[] teamIds = shown.Ids;
        List<TeamMembership> memberships = await db.TeamMemberships.AsNoTracking()
            .Include(membership => membership.Person)
            .Where(membership => teamIds.Contains(membership.TeamId) && membership.Role != TeamRole.Guest && membership.Person.DeactivatedAt == null)
            .ToListAsync(cancellationToken);
        long[] personIds = memberships.Select(membership => membership.PersonId).Distinct().ToArray();
        ILookup<long, WorkloadTask> tasks = await ReadTasksAsync(new TaskWindow(teamIds, personIds, weekStarts[0], WorkingCalendar.EndOfWeek(weekStarts[^1])), cancellationToken);
        IQueryable<long> people = db.People.Where(person => personIds.Contains(person.Id)).Select(person => person.Id);
        IReadOnlyList<MemberWeeklyCapacities> read = await db.ReadWeeklyCapacitiesAsync([WeeklyCapacityMeasure.TASK_COUNT], people, cancellationToken);
        Dictionary<long, decimal> capacities = read.ToDictionary(member => member.PersonId, member => member.Lines.Single().Effective!.Value);

        ILookup<long, TeamMembership> byTeam = memberships.ToLookup(membership => membership.TeamId);
        List<WorkloadGroup> groups = shown.Teams.Select(team => new WorkloadGroup(team.Id, team.Name, byTeam[team.Id]
            .OrderBy(membership => membership.Person.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(membership => membership.PersonId)
            .Select(membership =>
            {
                List<WorkloadTask> own = tasks[membership.PersonId].ToList();
                return new WorkloadMember(PersonSummary.From(membership.Person), capacities[membership.PersonId],
                    weekStarts.Select(start => WorkloadWeek.From(start, own)).ToList(), own);
            })
            .ToList())).ToList();
        return new TeamWorkload(shown.Top.Id, shown.Top.Name, weekStarts, calendar.StartOfWeek(calendar.Today), settings.WorkWeek, groups);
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

    /// <summary>The open, dated tasks of the window's people that span it, by assignee, each named after a readable project it is listed in: one in view first, then its Home.</summary>
    private async Task<ILookup<long, WorkloadTask>> ReadTasksAsync(TaskWindow window, CancellationToken cancellationToken)
    {
        long[] teamIds = window.TeamIds;
        long[] personIds = window.PersonIds;
        DateOnly from = window.From;
        DateOnly to = window.To;
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> counted = db.Tasks.AsNoTracking().Where(task => task.ClosedAt == null && task.AssigneeId != null && personIds.Contains(task.AssigneeId.Value)
                                                                             && task.DueDate >= from && (task.StartDate ?? task.DueDate) <= to);
        IQueryable<long> readable = db.Tasks.Where(scope.Tasks).Select(task => task.Id);
        IQueryable<Project> readableProjects = db.Projects.Where(scope.Projects);
        IQueryable<long> viewed = readableProjects.Where(project => teamIds.Contains(project.TeamId)).Select(project => project.Id);
        IQueryable<TaskListing> listings = db.TaskListings();
        var rows = await counted
            .OrderBy(task => task.StartDate ?? task.DueDate).ThenBy(task => task.DueDate).ThenBy(task => task.Id)
            .Select(task => new
            {
                task.Id,
                task.Name,
                AssigneeId = task.AssigneeId!.Value,
                task.StartDate,
                DueDate = task.DueDate!.Value,
                IsReadable = readable.Contains(task.Id),
                IsInView = listings.Any(listing => listing.TaskId == task.Id && viewed.Contains(listing.ProjectId)),
                ProjectName = readableProjects
                    .Where(project => listings.Any(listing => listing.TaskId == task.Id && listing.ProjectId == project.Id))
                    .OrderBy(project => viewed.Contains(project.Id) ? 0 : 1).ThenBy(project => project.Id == task.ProjectId ? 0 : 1).ThenBy(project => project.Id)
                    .Select(project => project.Name)
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        return rows.ToLookup(row => row.AssigneeId, row => row.IsReadable
            ? new WorkloadTask(row.Id, row.Name, row.ProjectName, row.StartDate ?? row.DueDate, row.DueDate, row.IsInView ? WorkloadTaskKind.InView : WorkloadTaskKind.Other)
            : new WorkloadTask(null, null, null, row.StartDate ?? row.DueDate, row.DueDate, WorkloadTaskKind.Private));
    }

    /// <summary>Whose tasks between which days are read, and which teams' projects are in view.</summary>
    private sealed record TaskWindow(long[] TeamIds, long[] PersonIds, DateOnly From, DateOnly To);
}
