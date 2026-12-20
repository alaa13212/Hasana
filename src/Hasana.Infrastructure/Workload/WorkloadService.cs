using Hasana.Application.Calendar;
using Hasana.Application.Capacity;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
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

internal sealed class WorkloadService(HasanaDbContext db, IVisibility visibility, IWorkingCalendarService calendars, IWorkloadAccess access, TimeProvider clock) : IWorkloadService
{
    public async Task<TeamWorkload> GetTeamAsync(TeamWorkloadQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        TeamSubtree shown = await access.RequireTeamsAsync(query.TeamId, cancellationToken);
        CalendarSettings settings = await calendars.GetCalendarSettingsAsync(cancellationToken);
        WorkingCalendar calendar = new(settings, clock);
        DateOnly[] weekStarts = WeekStarts(calendar, query);
        WeeklyCapacityMeasure measure = await db.ResolveWeeklyCapacityMeasureAsync(query.Measure, cancellationToken);
        long[] teamIds = shown.Ids;
        List<TeamMembership> memberships = await db.TeamMemberships.AsNoTracking()
            .Include(membership => membership.Person)
            .Where(membership => teamIds.Contains(membership.TeamId) && membership.Role != TeamRole.Guest && membership.Person.DeactivatedAt == null)
            .ToListAsync(cancellationToken);
        long[] personIds = memberships.Select(membership => membership.PersonId).Distinct().ToArray();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        TaskWindow window = new(teamIds, scope, weekStarts[0], WorkingCalendar.EndOfWeek(weekStarts[^1]), measure);
        IQueryable<TaskItem> dated = DatedIn(window);
        ILookup<long, WorkloadTask> tasks = (await ReadTasksAsync(dated.Where(task => task.AssigneeId != null && personIds.Contains(task.AssigneeId.Value)), window, cancellationToken))
            .ToLookup(read => read.AssigneeId!.Value, read => read.Task);
        ILookup<long, WorkloadTask> waiting = (await ReadTasksAsync(dated.Where(scope.Tasks)
                .Where(task => task.AssigneeId == null && task.AssigneeTeamId != null && teamIds.Contains(task.AssigneeTeamId.Value)), window, cancellationToken))
            .ToLookup(read => read.AssigneeTeamId!.Value, read => read.Task);
        IReadOnlyDictionary<long, TriageRights> triage = await access.ReadTriageAsync(shown, cancellationToken);
        IQueryable<long> people = db.People.Where(person => personIds.Contains(person.Id)).Select(person => person.Id);
        IReadOnlyList<MemberWeeklyCapacities> read = await db.ReadWeeklyCapacitiesAsync([measure], people, cancellationToken);
        Dictionary<long, decimal?> capacities = read.ToDictionary(member => member.PersonId, member => member.Lines.Single().Effective);
        WorkloadWeekLoads loads = new(calendar, measure);

        ILookup<long, TeamMembership> byTeam = memberships.ToLookup(membership => membership.TeamId);
        List<WorkloadGroup> groups = shown.Teams.Select(team => new WorkloadGroup(team.Id, team.Name, byTeam[team.Id]
            .OrderBy(membership => membership.Person.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(membership => membership.PersonId)
            .Select(membership =>
            {
                List<WorkloadTask> own = tasks[membership.PersonId].ToList();
                return new WorkloadMember(PersonSummary.From(membership.Person), capacities[membership.PersonId],
                    weekStarts.Select(start => loads.Sum(start, own)).ToList(), own.Select(Shown).ToList());
            })
            .ToList(), waiting[team.Id].ToList(), triage[team.Id])).ToList();
        return new TeamWorkload(shown.Top.Id, shown.Top.Name, measure, weekStarts, calendar.StartOfWeek(calendar.Today), settings.WorkWeek, groups);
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

    /// <summary>The task as the reader sees it: one they may not read keeps its dates and kind, and shows no value though its weeks sum it.</summary>
    private static WorkloadTask Shown(WorkloadTask task) => task.Kind == WorkloadTaskKind.Private ? task with { Value = null } : task;

    /// <summary>The open tasks with a Due date that span the window's days.</summary>
    private IQueryable<TaskItem> DatedIn(TaskWindow window)
    {
        DateOnly from = window.From;
        DateOnly to = window.To;
        return db.Tasks.AsNoTracking().Where(task => task.ClosedAt == null && task.DueDate >= from && (task.StartDate ?? task.DueDate) <= to);
    }

    /// <summary>
    ///     The <paramref name="counted" /> tasks, earliest first, each named after a readable project it is listed in (one in view first, then its Home) and
    ///     with its value of the window's number field.
    /// </summary>
    private async Task<IReadOnlyList<AssignedTask>> ReadTasksAsync(IQueryable<TaskItem> counted, TaskWindow window, CancellationToken cancellationToken)
    {
        ReadScope scope = window.Scope;
        IQueryable<long> readable = db.Tasks.Where(scope.Tasks).Select(task => task.Id);
        IQueryable<Project> readableProjects = db.Projects.Where(scope.Projects);
        IQueryable<long> viewed = access.ViewProjectIds(scope, window.TeamIds);
        IQueryable<TaskListing> listings = db.TaskListings();
        bool isMeasured = !window.Measure.IsTaskCount;
        IQueryable<CustomField> fields = db.CustomFields.Where(field => !field.IsOffList && field.Kind == CustomFieldKind.Number).WhereNameIs(field => field.Name, window.Measure.FieldName);
        IQueryable<TaskFieldValue> values = db.TaskFieldValues;
        var rows = await counted
            .OrderBy(task => task.StartDate ?? task.DueDate).ThenBy(task => task.DueDate).ThenBy(task => task.Id)
            .Select(task => new
            {
                task.Id,
                task.Name,
                task.AssigneeId,
                task.AssigneeTeamId,
                task.StartDate,
                DueDate = task.DueDate!.Value,
                IsReadable = readable.Contains(task.Id),
                IsInView = listings.Any(listing => listing.TaskId == task.Id && viewed.Contains(listing.ProjectId)),
                ProjectName = readableProjects
                    .Where(project => listings.Any(listing => listing.TaskId == task.Id && listing.ProjectId == project.Id))
                    .OrderBy(project => viewed.Contains(project.Id) ? 0 : 1).ThenBy(project => project.Id == task.ProjectId ? 0 : 1).ThenBy(project => project.Id)
                    .Select(project => project.Name)
                    .FirstOrDefault(),
                Value = isMeasured
                    ? values.Where(value => value.TaskId == task.Id && value.CustomFieldId == fields
                            .Where(field => listings.Any(listing => listing.TaskId == task.Id && listing.ProjectId == field.ProjectId))
                            .OrderBy(field => field.ProjectId == task.ProjectId ? 0 : 1).ThenBy(field => field.ProjectId)
                            .Select(field => field.Id).FirstOrDefault())
                        .Select(value => value.Number).FirstOrDefault()
                    : null,
            })
            .ToListAsync(cancellationToken);
        return rows.Select(row => new AssignedTask(row.AssigneeId, row.AssigneeTeamId, row.IsReadable
            ? new WorkloadTask(row.Id, row.Name, row.ProjectName, row.StartDate ?? row.DueDate, row.DueDate, row.IsInView ? WorkloadTaskKind.InView : WorkloadTaskKind.Other, row.Value)
            : new WorkloadTask(null, null, null, row.StartDate ?? row.DueDate, row.DueDate, WorkloadTaskKind.Private, row.Value))).ToList();
    }

    /// <summary>A Workload task with the person and team it is assigned to; no person while it waits in the team's Intake.</summary>
    private sealed record AssignedTask(long? AssigneeId, long? AssigneeTeamId, WorkloadTask Task);

    /// <summary>Between which days tasks are read, which teams' projects are in view, what the reader may read, and what the tasks are measured in.</summary>
    private sealed record TaskWindow(long[] TeamIds, ReadScope Scope, DateOnly From, DateOnly To, WeeklyCapacityMeasure Measure);
}
