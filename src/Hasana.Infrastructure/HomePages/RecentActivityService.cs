using System.Linq.Expressions;
using Hasana.Application.Calendar;
using Hasana.Application.HomePages;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Goals;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.HomePages;

internal sealed class RecentActivityService(HasanaDbContext db, IWidgetTeams widgetTeams, IVisibility visibility, IWorkingCalendarService calendars, TimeProvider clock) : IRecentActivityService
{
    private static readonly ProjectActivityKind[] PROJECT_KINDS = [ProjectActivityKind.Made, ProjectActivityKind.Completed, ProjectActivityKind.Reopened];

    private static readonly GoalStatus[] OPEN_VALUES = GoalStatusUpdate.OPEN_VALUES.ToArray();

    /// <summary>The entries that completed a task.</summary>
    private static readonly Expression<Func<TaskActivity, bool>> IS_COMPLETING = entry =>
        entry.Kind == ActivityKind.StatusChanged && WorkStatusExtensions.REACHED_NAMES.Contains(entry.To!) && !WorkStatusExtensions.REACHED_NAMES.Contains(entry.From!);

    /// <summary>The entries that completed a task or took its completion back.</summary>
    private static readonly Expression<Func<TaskActivity, bool>> IS_TURNING = entry =>
        entry.Kind == ActivityKind.StatusChanged && WorkStatusExtensions.REACHED_NAMES.Contains(entry.To!) != WorkStatusExtensions.REACHED_NAMES.Contains(entry.From!);

    public async Task<RecentActivity> GetAsync(RecentActivityQuery query, CancellationToken cancellationToken)
    {
        Span span = await ReadSpanAsync(query, cancellationToken);
        if (span.TeamIds.Length == 0)
            return new RecentActivity(HasTeams: false, [], HasMore: false);

        int count = Math.Max(1, query.Count);
        List<Line> lines = await Entries(span)
            .GroupBy(entry => new { entry.Kind, entry.ActorKind, entry.ActorId, entry.RuleId, entry.ProjectId, entry.Day })
            .Select(entries => new Line { Kind = entries.Key.Kind, EntryId = entries.Max(entry => entry.EntryId), At = entries.Max(entry => entry.At), Count = entries.Count() })
            .OrderByDescending(line => line.At).ThenBy(line => line.Kind).ThenByDescending(line => line.EntryId)
            .Take(count + 1)
            .ToListAsync(cancellationToken);
        return new RecentActivity(HasTeams: true, await ReadItemsAsync(lines.Take(count).ToList(), span, cancellationToken), lines.Count > count);
    }

    public async Task<IReadOnlyList<RecentActivityItem>> GetRepeatsAsync(ActivityRepeatsQuery query, CancellationToken cancellationToken)
    {
        Span span = await ReadSpanAsync(query, cancellationToken);
        IQueryable<Entry> entries = Entries(span).Where(entry => entry.Kind == query.Kind);
        if (await entries.Where(entry => entry.EntryId == query.EntryId).FirstOrDefaultAsync(cancellationToken) is not { } latest)
            return [];

        List<Line> lines = await entries
            .Where(entry => entry.ActorKind == latest.ActorKind && entry.ActorId == latest.ActorId && entry.RuleId == latest.RuleId && entry.ProjectId == latest.ProjectId && entry.Day == latest.Day)
            .OrderByDescending(entry => entry.At).ThenByDescending(entry => entry.EntryId)
            .Select(entry => new Line { Kind = entry.Kind, EntryId = entry.EntryId, At = entry.At, Count = 1 })
            .ToListAsync(cancellationToken);
        return await ReadItemsAsync(lines, span, cancellationToken);
    }

    private async Task<Span> ReadSpanAsync(WidgetTeamsQuery query, CancellationToken cancellationToken)
    {
        long[] teamIds = (await widgetTeams.ReadAsync(query, cancellationToken)).Select(team => team.Id).ToArray();
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        return new Span(teamIds, calendar.StartOf(calendar.Today.AddDays(1 - RecentActivity.DAYS)), calendar.TimeZoneId, await visibility.GetScopeAsync(cancellationToken));
    }

    /// <summary>Everything done over <paramref name="span" />, each thing alone.</summary>
    private IQueryable<Entry> Entries(Span span) => Completions(span).Concat(MilestoneMoves(span)).Concat(ProjectChanges(span)).Concat(TargetFinishMoves(span)).Concat(ProjectUpdates(span)).Concat(GoalChanges(span)).Concat(GoalUpdates(span));

    /// <summary>The work of the teams the caller may read.</summary>
    private IQueryable<TaskItem> TasksIn(Span span) => db.WorkOf(span.TeamIds).Where(span.Scope.Tasks);

    private IQueryable<long> ProjectIdsIn(Span span)
    {
        long[] teamIds = span.TeamIds;
        return db.Projects.Where(span.Scope.Projects).Where(project => teamIds.Contains(project.TeamId)).Select(project => project.Id);
    }

    /// <summary>The last completion of each task on each day it was not opened again on.</summary>
    private IQueryable<Entry> Completions(Span span)
    {
        (_, DateTimeOffset from, string zone, _) = span;
        IQueryable<TaskActivity> entries = db.TaskActivities.Where(entry => entry.At >= from);
        var turnings = entries.Where(IS_TURNING).Select(entry => new { entry.Id, entry.TaskId, Day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(entry.At.UtcDateTime, zone)) });
        return entries.Where(IS_COMPLETING)
            .Join(TasksIn(span), entry => entry.TaskId, task => task.Id,
                (entry, task) => new { Entry = entry, Task = task, Day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(entry.At.UtcDateTime, zone)) })
            .Where(done => !turnings.Any(later => later.TaskId == done.Entry.TaskId && later.Day == done.Day && later.Id > done.Entry.Id))
            .Select(done => new Entry
            {
                Kind = done.Task.IsMilestone ? RecentActivityKind.MilestoneReached : RecentActivityKind.TaskCompleted,
                EntryId = done.Entry.Id,
                At = done.Entry.At,
                Day = done.Day,
                ActorKind = done.Entry.ActorKind,
                ActorId = done.Entry.ActorId,
                RuleId = done.Entry.RuleId,
                ProjectId = done.Task.ProjectId,
            });
    }

    /// <summary>The moves of each Milestone and each Target finish by each Actor on each day, as one from the first date it had to the last; none where it ended where it began or without a date.</summary>
    private IQueryable<DateMove> DateMoves(Span span)
    {
        (_, DateTimeOffset from, string zone, _) = span;
        var ends = db.ProjectActivities.Where(entry => entry.At >= from && (entry.Kind == ProjectActivityKind.MilestoneMoved || entry.Kind == ProjectActivityKind.TargetFinishMoved))
            .GroupBy(entry => new
            {
                entry.Kind,
                SubjectId = entry.MilestoneId ?? entry.ProjectId,
                entry.ActorKind,
                entry.ActorId,
                entry.RuleId,
                Day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(entry.At.UtcDateTime, zone)),
            })
            .Select(moves => new { moves.Key.Day, LastId = moves.Max(entry => entry.Id), FirstId = moves.Min(entry => entry.FromDate != null ? (long?)entry.Id : null) });
        return from end in ends
               join last in db.ProjectActivities on end.LastId equals last.Id
               join first in db.ProjectActivities on end.FirstId equals first.Id
               where last.ToDate != null && first.FromDate != last.ToDate
               select new DateMove { Entry = last, Day = end.Day, From = first.FromDate!.Value };
    }

    private IQueryable<Entry> MilestoneMoves(Span span) =>
        DateMoves(span).Join(TasksIn(span).Where(task => task.IsMilestone), move => move.Entry.MilestoneId, task => task.Id, (move, task) => new Entry
        {
            Kind = RecentActivityKind.MilestoneMoved,
            EntryId = move.Entry.Id,
            At = move.Entry.At,
            Day = move.Day,
            ActorKind = move.Entry.ActorKind,
            ActorId = move.Entry.ActorId,
            RuleId = move.Entry.RuleId,
            ProjectId = task.ProjectId,
        });

    private IQueryable<Entry> TargetFinishMoves(Span span)
    {
        IQueryable<long> projectIds = ProjectIdsIn(span);
        return DateMoves(span).Where(move => move.Entry.Kind == ProjectActivityKind.TargetFinishMoved && projectIds.Contains(move.Entry.ProjectId)).Select(move => new Entry
        {
            Kind = RecentActivityKind.TargetFinishMoved,
            EntryId = move.Entry.Id,
            At = move.Entry.At,
            Day = move.Day,
            ActorKind = move.Entry.ActorKind,
            ActorId = move.Entry.ActorId,
            RuleId = move.Entry.RuleId,
            ProjectId = null,
        });
    }

    /// <summary>The making of projects, and the last completion and reopening of each by each Actor on each day.</summary>
    private IQueryable<Entry> ProjectChanges(Span span)
    {
        (_, DateTimeOffset from, string zone, _) = span;
        IQueryable<long> projectIds = ProjectIdsIn(span);
        var changes = db.ProjectActivities.Where(entry => entry.At >= from && PROJECT_KINDS.Contains(entry.Kind) && projectIds.Contains(entry.ProjectId))
            .Select(entry => new { Entry = entry, Day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(entry.At.UtcDateTime, zone)) });
        return changes
            .Where(change => !changes.Any(later => later.Entry.ProjectId == change.Entry.ProjectId && later.Entry.Kind == change.Entry.Kind && later.Day == change.Day && later.Entry.Id > change.Entry.Id
                                                   && later.Entry.ActorKind == change.Entry.ActorKind && later.Entry.ActorId == change.Entry.ActorId && later.Entry.RuleId == change.Entry.RuleId))
            .Select(change => new Entry
            {
                Kind = change.Entry.Kind == ProjectActivityKind.Made ? RecentActivityKind.ProjectCreated
                    : change.Entry.Kind == ProjectActivityKind.Completed ? RecentActivityKind.ProjectCompleted
                    : RecentActivityKind.ProjectReopened,
                EntryId = change.Entry.Id,
                At = change.Entry.At,
                Day = change.Day,
                ActorKind = change.Entry.ActorKind,
                ActorId = change.Entry.ActorId,
                RuleId = change.Entry.RuleId,
                ProjectId = null,
            });
    }

    private IQueryable<Entry> ProjectUpdates(Span span)
    {
        (_, DateTimeOffset from, string zone, _) = span;
        IQueryable<long> projectIds = ProjectIdsIn(span);
        return db.StatusUpdates.Where(update => update.PostedAt >= from && !update.IsImported && projectIds.Contains(update.ProjectId)).Select(update => new Entry
        {
            Kind = RecentActivityKind.StatusUpdatePosted,
            EntryId = update.Id,
            At = update.PostedAt,
            Day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(update.PostedAt.UtcDateTime, zone)),
            ActorKind = update.IsByAgent ? ActorKind.Agent : ActorKind.Person,
            ActorId = update.AuthorId,
            RuleId = null,
            ProjectId = null,
        });
    }

    private IQueryable<long> GoalIdsIn(Span span)
    {
        long[] teamIds = span.TeamIds;
        return db.Goals.Where(span.Scope.Goals).Where(goal => goal.TeamId != null && teamIds.Contains(goal.TeamId.Value)).Select(goal => goal.Id);
    }

    /// <summary>The making and closing of goals.</summary>
    private IQueryable<Entry> GoalChanges(Span span)
    {
        (_, DateTimeOffset from, string zone, _) = span;
        IQueryable<long> goalIds = GoalIdsIn(span);
        return db.GoalActivities.Where(entry => entry.At >= from && (entry.Kind == GoalActivityKind.Made || entry.Kind == GoalActivityKind.Closed) && goalIds.Contains(entry.GoalId)).Select(entry => new Entry
        {
            Kind = entry.Kind == GoalActivityKind.Made ? RecentActivityKind.GoalCreated : RecentActivityKind.GoalClosed,
            EntryId = entry.Id,
            At = entry.At,
            Day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(entry.At.UtcDateTime, zone)),
            ActorKind = entry.ActorKind,
            ActorId = entry.ActorId,
            RuleId = null,
            ProjectId = null,
        });
    }

    private IQueryable<Entry> GoalUpdates(Span span)
    {
        (_, DateTimeOffset from, string zone, _) = span;
        IQueryable<long> goalIds = GoalIdsIn(span);
        return db.GoalStatusUpdates.Where(update => update.PostedAt >= from && !update.IsImported && OPEN_VALUES.Contains(update.Value) && goalIds.Contains(update.GoalId)).Select(update => new Entry
        {
            Kind = RecentActivityKind.GoalUpdated,
            EntryId = update.Id,
            At = update.PostedAt,
            Day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(update.PostedAt.UtcDateTime, zone)),
            ActorKind = ActorKind.Person,
            ActorId = update.AuthorId,
            RuleId = null,
            ProjectId = null,
        });
    }

    /// <summary>What <paramref name="lines" /> show, in their order.</summary>
    private async Task<IReadOnlyList<RecentActivityItem>> ReadItemsAsync(IReadOnlyList<Line> lines, Span span, CancellationToken cancellationToken)
    {
        ReadScope scope = span.Scope;
        long[] taskEntryIds = IdsOf(RecentActivityKind.TaskCompleted, RecentActivityKind.MilestoneReached);
        long[] projectEntryIds = IdsOf(RecentActivityKind.MilestoneMoved, RecentActivityKind.ProjectCreated, RecentActivityKind.ProjectCompleted, RecentActivityKind.ProjectReopened, RecentActivityKind.TargetFinishMoved);
        long[] updateIds = IdsOf(RecentActivityKind.StatusUpdatePosted);
        long[] goalEntryIds = IdsOf(RecentActivityKind.GoalCreated, RecentActivityKind.GoalClosed);
        long[] goalUpdateIds = IdsOf(RecentActivityKind.GoalUpdated);
        Dictionary<long, TaskActivity> completions = await db.TaskActivities.AsNoTracking().Include(entry => entry.Actor).Include(entry => entry.Rule).Include(entry => entry.Task)
            .Where(entry => taskEntryIds.Contains(entry.Id)).ToDictionaryAsync(entry => entry.Id, cancellationToken);
        Dictionary<long, ProjectActivity> changes = await db.ProjectActivities.AsNoTracking().Include(entry => entry.Actor).Include(entry => entry.Rule).Include(entry => entry.Project)
            .Where(entry => projectEntryIds.Contains(entry.Id)).ToDictionaryAsync(entry => entry.Id, cancellationToken);
        long[] moveIds = IdsOf(RecentActivityKind.MilestoneMoved, RecentActivityKind.TargetFinishMoved);
        Dictionary<long, DateOnly> movedFrom = await DateMoves(span).Where(move => moveIds.Contains(move.Entry.Id)).ToDictionaryAsync(move => move.Entry.Id, move => move.From, cancellationToken);
        Dictionary<long, StatusUpdate> updates = await db.StatusUpdates.AsNoTracking().Include(update => update.Author).Include(update => update.Project)
            .Where(update => updateIds.Contains(update.Id)).ToDictionaryAsync(update => update.Id, cancellationToken);
        Dictionary<long, GoalActivity> goals = await db.GoalActivities.AsNoTracking().Include(entry => entry.Actor).Include(entry => entry.Goal)
            .Where(entry => goalEntryIds.Contains(entry.Id)).ToDictionaryAsync(entry => entry.Id, cancellationToken);
        Dictionary<long, GoalStatusUpdate> goalUpdates = await db.GoalStatusUpdates.AsNoTracking().Include(update => update.Author).Include(update => update.Goal)
            .Where(update => goalUpdateIds.Contains(update.Id)).ToDictionaryAsync(update => update.Id, cancellationToken);
        long[] milestoneIds = changes.Values.Select(entry => entry.MilestoneId).OfType<long>().Distinct().ToArray();
        Dictionary<long, TaskItem> milestones = await db.Tasks.AsNoTracking().Where(task => milestoneIds.Contains(task.Id)).ToDictionaryAsync(task => task.Id, cancellationToken);
        IReadOnlySet<long> known = await db.ReadKnownRulesAsync(scope, completions.Values.Select(entry => entry.RuleId).Concat(changes.Values.Select(entry => entry.RuleId)), cancellationToken);
        long[] projectIds = completions.Values.Select(entry => entry.Task).Concat(milestones.Values).Select(task => task.ProjectId).Distinct().ToArray();
        Dictionary<long, string> projectNames = await db.Projects.Where(scope.Projects).Where(project => projectIds.Contains(project.Id)).ToDictionaryAsync(project => project.Id, project => project.Name, cancellationToken);

        return lines.Select(ItemOf).OfType<RecentActivityItem>().ToList();

        long[] IdsOf(params RecentActivityKind[] kinds) => lines.Where(line => kinds.Contains(line.Kind)).Select(line => line.EntryId).ToArray();

        bool IsKnown(long? ruleId) => ruleId is { } id && known.Contains(id);

        RecentActivityItem? ItemOf(Line line) => line.Kind switch
        {
            RecentActivityKind.TaskCompleted or RecentActivityKind.MilestoneReached => completions.GetValueOrDefault(line.EntryId) is { } entry
                ? RecentActivityItem.FromTask(entry, new RecentActivityReadout(line.Count, IsKnown(entry.RuleId)) { ProjectName = projectNames.GetValueOrDefault(entry.Task.ProjectId) })
                : null,
            RecentActivityKind.StatusUpdatePosted => updates.GetValueOrDefault(line.EntryId) is { } update ? RecentActivityItem.FromUpdate(update, line.Count) : null,
            RecentActivityKind.GoalCreated or RecentActivityKind.GoalClosed => goals.GetValueOrDefault(line.EntryId) is { } entry ? RecentActivityItem.FromGoal(entry, line.Count) : null,
            RecentActivityKind.GoalUpdated => goalUpdates.GetValueOrDefault(line.EntryId) is { } update ? RecentActivityItem.FromGoalUpdate(update, line.Count) : null,
            _ => changes.GetValueOrDefault(line.EntryId) is { } entry ? ItemOfChange(entry, line) : null,
        };

        RecentActivityItem? ItemOfChange(ProjectActivity entry, Line line)
        {
            TaskItem? milestone = entry.MilestoneId is { } milestoneId ? milestones.GetValueOrDefault(milestoneId) : null;
            RecentActivityReadout readout = new(line.Count, IsKnown(entry.RuleId))
            {
                ProjectName = milestone is null ? null : projectNames.GetValueOrDefault(milestone.ProjectId),
                MovedFrom = movedFrom.TryGetValue(entry.Id, out DateOnly from) ? from : null,
            };
            if (entry.MilestoneId is null)
                return RecentActivityItem.FromProject(entry, readout);

            return milestone is null ? null : RecentActivityItem.FromMove((entry, milestone), readout);
        }
    }

    /// <summary>One Actor's moves of a date on one day: the last of them, and the date before the first.</summary>
    private sealed class DateMove
    {
        public ProjectActivity Entry { get; init; } = null!;

        public DateOnly Day { get; init; }

        public DateOnly From { get; init; }
    }

    /// <summary>One thing done and the row that records it.</summary>
    private sealed class Entry
    {
        public RecentActivityKind Kind { get; init; }

        public long EntryId { get; init; }

        public DateTimeOffset At { get; init; }

        public DateOnly Day { get; init; }

        public ActorKind ActorKind { get; init; }

        public long? ActorId { get; init; }

        public long? RuleId { get; init; }

        /// <summary>The id of the project that owns the task; null for a project or a goal.</summary>
        public long? ProjectId { get; init; }
    }

    /// <summary>One line of the list, by the latest thing it holds.</summary>
    private sealed class Line
    {
        public RecentActivityKind Kind { get; init; }

        public long EntryId { get; init; }

        public DateTimeOffset At { get; init; }

        public int Count { get; init; }
    }

    /// <summary>Whose activity is read, since when, in days of which time zone, and what the caller may read.</summary>
    private readonly record struct Span(long[] TeamIds, DateTimeOffset From, string TimeZone, ReadScope Scope);
}
