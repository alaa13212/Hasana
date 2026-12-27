using Hasana.Application.Calendar;
using Hasana.Application.HomePages;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.Calendar;
using Hasana.Domain.Goals;
using Hasana.Domain.HomePages;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.HomePages;

internal sealed class WidgetDeadlinesService(
    HasanaDbContext db,
    IWidgetTeams widgetTeams,
    IVisibility visibility,
    IStatusOwings owings,
    ITaskRows rows,
    ITaskAccess access,
    IWorkingCalendarService calendars,
    TimeProvider clock) : IWidgetDeadlinesService
{
    public async Task<WidgetDeadlines> GetAsync(WidgetDeadlinesQuery query, CancellationToken cancellationToken)
    {
        long[] teamIds = (await widgetTeams.ReadAsync(query, cancellationToken)).Select(team => team.Id).ToArray();
        if (teamIds.Length == 0)
            return new WidgetDeadlines(HasTeams: false, [], 0, 0, 0);

        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        DateOnly today = calendar.Today;
        DateOnly until = today.AddDays(WidgetDeadlines.DAYS_AHEAD);
        Reading reading = new(teamIds, await visibility.GetScopeAsync(cancellationToken), calendar);
        IQueryable<Entry> dated = Dated(reading);
        List<Entry> owed = await ReadStatusUpdatesDueAsync(reading, cancellationToken);
        IQueryable<Entry> asked = query.IsPast ? dated.Where(entry => entry.Day < today) : dated.Where(entry => entry.Day >= today && entry.Day <= until);
        List<Entry> askedOwed = owed.Where(entry => query.IsPast ? entry.Day < today : entry.Day >= today && entry.Day <= until).ToList();
        IOrderedQueryable<Entry> soonestFirst = asked.Where(entry => entry.IsReadable).Select(entry => new Entry { Kind = entry.Kind, ItemId = entry.ItemId, Day = entry.Day, IsReadable = true }).OrderBy(entry => entry.Day).ThenBy(entry => entry.Kind).ThenBy(entry => entry.ItemId);
        IEnumerable<Entry> merged = (await (query.IsWhole ? soonestFirst : soonestFirst.Take(WidgetPlace.ROWS_WIDE)).ToListAsync(cancellationToken)).Concat(askedOwed.Where(entry => entry.IsReadable))
            .OrderBy(entry => entry.Day).ThenBy(entry => entry.Kind).ThenBy(entry => entry.ItemId);
        List<Entry> shown = (query.IsWhole ? merged : merged.Take(WidgetPlace.ROWS_WIDE)).ToList();
        Dictionary<bool, int> counts = await asked.GroupBy(entry => entry.IsReadable).Select(entries => new { IsReadable = entries.Key, Count = entries.Count() })
            .ToDictionaryAsync(entries => entries.IsReadable, entries => entries.Count, cancellationToken);
        return new WidgetDeadlines(HasTeams: true, await ReadItemsAsync(shown, reading, cancellationToken),
            counts.GetValueOrDefault(true) + askedOwed.Count(entry => entry.IsReadable),
            counts.GetValueOrDefault(false) + askedOwed.Count(entry => !entry.IsReadable),
            (query.IsPast ? counts.Values.Sum() : await dated.CountAsync(entry => entry.Day < today, cancellationToken)) + owed.Count(entry => entry.Day < today));
    }

    /// <summary>The Due dates, Milestones, Target finishes and ends of Goal periods still ahead of or missed by the teams of <paramref name="reading" />.</summary>
    private IQueryable<Entry> Dated(Reading reading)
    {
        (long[] teamIds, ReadScope scope, _) = reading;
        IQueryable<TaskItem> readableTasks = db.Tasks.Where(scope.Tasks);
        IQueryable<long> readableProjectIds = db.Projects.Where(scope.Projects).Select(project => project.Id);
        IQueryable<long> readableGoalIds = db.Goals.Where(scope.Goals).Select(goal => goal.Id);
        IQueryable<Entry> tasks = db.WorkOf(teamIds)
            .Where(task => task.ClosedAt == null && task.DueDate != null && !db.OpenDueDatePauses.Any(pause => pause.TaskId == task.Id))
            .Select(task => new Entry
            {
                Kind = task.IsMilestone ? DeadlineKind.Milestone : DeadlineKind.Task,
                ItemId = task.Id,
                Day = task.DueDate!.Value,
                IsReadable = readableTasks.Any(readable => readable.Id == task.Id),
            });
        IQueryable<Entry> targets = db.Projects.Where(Project.IS_IN_WORK)
            .Where(project => project.Kind == ProjectKind.Delivery && project.TargetFinish != null && teamIds.Contains(project.TeamId))
            .Select(project => new Entry { Kind = DeadlineKind.TargetFinish, ItemId = project.Id, Day = project.TargetFinish!.Value, IsReadable = readableProjectIds.Contains(project.Id) });
        IQueryable<Entry> periods = OpenGoals(teamIds)
            .Select(goal => new Entry { Kind = DeadlineKind.GoalPeriodEnd, ItemId = goal.Id, Day = goal.Period.EndsOn, IsReadable = readableGoalIds.Contains(goal.Id) });
        return tasks.Concat(targets).Concat(periods);
    }

    private IQueryable<Goal> OpenGoals(long[] teamIds) => db.Goals.Where(goal => goal.ClosingUpdateId == null && goal.TeamId != null && teamIds.Contains(goal.TeamId.Value));

    /// <summary>The next Status update each project and open goal of the teams of <paramref name="reading" /> owes, a project's missed one while it is late.</summary>
    private async Task<List<Entry>> ReadStatusUpdatesDueAsync(Reading reading, CancellationToken cancellationToken)
    {
        (long[] teamIds, ReadScope scope, WorkingCalendar calendar) = reading;
        IReadOnlyList<ProjectStatusDue> projectDues = await owings.ReadNextAsync(db.Projects.Where(project => teamIds.Contains(project.TeamId)), calendar, cancellationToken);
        long[] owingIds = projectDues.Select(due => due.ProjectId).ToArray();
        HashSet<long> readableProjectIds = (await db.Projects.Where(scope.Projects).Where(project => owingIds.Contains(project.Id)).Select(project => project.Id).ToListAsync(cancellationToken)).ToHashSet();
        IQueryable<Goal> goals = OpenGoals(teamIds).Where(goal => goal.StatusCadence != StatusCadence.Off);
        HashSet<long> readableGoalIds = (await goals.Where(scope.Goals).Select(goal => goal.Id).ToListAsync(cancellationToken)).ToHashSet();
        List<GoalReminders> reminders = await goals.Select(GoalReminders.FROM_GOAL).ToListAsync(cancellationToken);
        int startMonth = await db.ReadGoalYearStartMonthAsync(cancellationToken);
        IEnumerable<Entry> ofGoals = reminders.Select(goal => (goal.GoalId, Day: goal.NextUpdateDue(calendar, startMonth))).Where(goal => goal.Day is not null)
            .Select(goal => new Entry { Kind = DeadlineKind.GoalStatusUpdate, ItemId = goal.GoalId, Day = goal.Day!.Value, IsReadable = readableGoalIds.Contains(goal.GoalId) });
        return projectDues.Select(due => new Entry { Kind = DeadlineKind.ProjectStatusUpdate, ItemId = due.ProjectId, Day = due.DueDate, IsReadable = readableProjectIds.Contains(due.ProjectId) })
            .Concat(ofGoals).ToList();
    }

    /// <summary>What the list shows of <paramref name="entries" />, in their order.</summary>
    private async Task<IReadOnlyList<WidgetDeadline>> ReadItemsAsync(List<Entry> entries, Reading reading, CancellationToken cancellationToken)
    {
        long[] taskIds = IdsOf(DeadlineKind.Task, DeadlineKind.Milestone);
        long[] projectIds = IdsOf(DeadlineKind.TargetFinish, DeadlineKind.ProjectStatusUpdate);
        long[] goalIds = IdsOf(DeadlineKind.GoalPeriodEnd, DeadlineKind.GoalStatusUpdate);
        IQueryable<TaskItem> tasks = db.Tasks.Where(task => taskIds.Contains(task.Id));
        Dictionary<long, TaskRow> taskRows = (await rows.ReadRowsAsync(tasks, reading.Calendar.Today, cancellationToken)).ToDictionary(row => row.Id);
        Dictionary<long, string> taskTeams = await tasks.Select(task => new { task.Id, TeamName = task.AssigneeTeam != null ? task.AssigneeTeam.Name : task.Project.Team.Name })
            .ToDictionaryAsync(task => task.Id, task => task.TeamName, cancellationToken);
        Dictionary<long, TaskPage> pages = (await db.ReadPagesOfReadableTasksAsync(reading.Scope, taskIds, cancellationToken)).ToDictionary(page => page.Id);
        IReadOnlySet<long> changeable = await access.FindChangeableAsync(tasks, cancellationToken);
        Dictionary<long, WidgetDeadlineItem> projects = await db.Projects.AsNoTracking().Where(project => projectIds.Contains(project.Id))
            .Select(project => new WidgetDeadlineItem(project.Id, project.Name, project.Owner, project.Team.Name)).ToDictionaryAsync(project => project.Id, cancellationToken);
        Dictionary<long, WidgetDeadlineItem> goals = await db.Goals.AsNoTracking().Where(goal => goalIds.Contains(goal.Id))
            .Select(goal => new WidgetDeadlineItem(goal.Id, goal.Name, goal.Owner, goal.Team!.Name)).ToDictionaryAsync(goal => goal.Id, cancellationToken);
        return entries.Select(ItemOf).OfType<WidgetDeadline>().ToList();

        long[] IdsOf(params DeadlineKind[] kinds) => entries.Where(entry => kinds.Contains(entry.Kind)).Select(entry => entry.ItemId).Distinct().ToArray();

        WidgetDeadline? ItemOf(Entry entry) => entry.Kind switch
        {
            DeadlineKind.Task or DeadlineKind.Milestone => taskRows.GetValueOrDefault(entry.ItemId) is { } row
                ? WidgetDeadline.OfTask(row, new WidgetDeadlineTask(taskTeams.GetValueOrDefault(row.Id, string.Empty), pages.GetValueOrDefault(row.Id)?.PageProjectName, changeable.Contains(row.Id)) { ProjectId = pages.GetValueOrDefault(row.Id)?.PageProjectId })
                : null,
            DeadlineKind.TargetFinish or DeadlineKind.ProjectStatusUpdate => projects.GetValueOrDefault(entry.ItemId) is { } project ? WidgetDeadline.Of(project, (entry.Kind, entry.Day)) : null,
            _ => goals.GetValueOrDefault(entry.ItemId) is { } goal ? WidgetDeadline.Of(goal, (entry.Kind, entry.Day)) : null,
        };
    }

    /// <summary>A day something of an item is due, and whether the reader may read the item.</summary>
    private sealed class Entry
    {
        public DeadlineKind Kind { get; init; }

        public long ItemId { get; init; }

        public DateOnly Day { get; init; }

        public bool IsReadable { get; init; }
    }

    /// <summary>Whose deadlines are read, what the caller may read, and the organisation's Working calendar.</summary>
    private readonly record struct Reading(long[] TeamIds, ReadScope Scope, WorkingCalendar Calendar);
}
