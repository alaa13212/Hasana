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
    private static readonly ProjectActivityKind[] PROJECT_KINDS = [ProjectActivityKind.Made, ProjectActivityKind.Completed, ProjectActivityKind.Reopened, ProjectActivityKind.TargetFinishMoved];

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
        return new RecentActivity(HasTeams: true, await ReadItemsAsync(lines.Take(count).ToList(), span.Scope, cancellationToken), lines.Count > count);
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
        return await ReadItemsAsync(lines, span.Scope, cancellationToken);
    }

    private async Task<Span> ReadSpanAsync(WidgetTeamsQuery query, CancellationToken cancellationToken)
    {
        long[] teamIds = (await widgetTeams.ReadAsync(query, cancellationToken)).Select(team => team.Id).ToArray();
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        return new Span(teamIds, calendar.StartOf(calendar.Today.AddDays(1 - RecentActivity.DAYS)), calendar.TimeZoneId, await visibility.GetScopeAsync(cancellationToken));
    }

    /// <summary>Everything done over <paramref name="span" />, each thing alone.</summary>
    private IQueryable<Entry> Entries(Span span) => Completions(span).Concat(MilestoneMoves(span)).Concat(ProjectChanges(span)).Concat(ProjectUpdates(span)).Concat(GoalChanges(span)).Concat(GoalUpdates(span));

    /// <summary>The tasks of the teams the caller may read, subtasks with their parent's assignee left out unless they are Milestones.</summary>
    private IQueryable<TaskItem> TasksIn(Span span)
    {
        IQueryable<long> ownWorkIds = db.Tasks.Where(TaskItem.IS_WORK_OF_ITS_OWN).Select(task => task.Id);
        long[] teamIds = span.TeamIds;
        return db.Tasks.Where(span.Scope.Tasks).Where(task => teamIds.Contains(task.AssigneeTeamId ?? task.Project.TeamId) && (task.IsMilestone || ownWorkIds.Contains(task.Id)));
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

    /// <summary>The last move of each Milestone by each Actor on each day.</summary>
    private IQueryable<Entry> MilestoneMoves(Span span)
    {
        (_, DateTimeOffset from, string zone, _) = span;
        var moves = db.ProjectActivities.Where(entry => entry.At >= from && entry.Kind == ProjectActivityKind.MilestoneMoved && entry.FromDate != null && entry.ToDate != null)
            .Select(entry => new { Entry = entry, Day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(entry.At.UtcDateTime, zone)) });
        return moves
            .Where(move => !moves.Any(later => later.Entry.MilestoneId == move.Entry.MilestoneId && later.Day == move.Day && later.Entry.Id > move.Entry.Id
                                               && later.Entry.ActorKind == move.Entry.ActorKind && later.Entry.ActorId == move.Entry.ActorId && later.Entry.RuleId == move.Entry.RuleId))
            .Join(TasksIn(span).Where(task => task.IsMilestone), move => move.Entry.MilestoneId, task => task.Id, (move, task) => new Entry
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
    }

    /// <summary>The making of projects, and the last completion, reopening and move of the Target finish of each by each Actor on each day.</summary>
    private IQueryable<Entry> ProjectChanges(Span span)
    {
        (long[] teamIds, DateTimeOffset from, string zone, ReadScope scope) = span;
        IQueryable<long> projectIds = db.Projects.Where(scope.Projects).Where(project => teamIds.Contains(project.TeamId)).Select(project => project.Id);
        var changes = db.ProjectActivities.Where(entry => entry.At >= from && PROJECT_KINDS.Contains(entry.Kind) && projectIds.Contains(entry.ProjectId))
            .Where(entry => entry.Kind != ProjectActivityKind.TargetFinishMoved || (entry.FromDate != null && entry.ToDate != null))
            .Select(entry => new { Entry = entry, Day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(entry.At.UtcDateTime, zone)) });
        return changes
            .Where(change => !changes.Any(later => later.Entry.ProjectId == change.Entry.ProjectId && later.Entry.Kind == change.Entry.Kind && later.Day == change.Day && later.Entry.Id > change.Entry.Id
                                                   && later.Entry.ActorKind == change.Entry.ActorKind && later.Entry.ActorId == change.Entry.ActorId && later.Entry.RuleId == change.Entry.RuleId))
            .Select(change => new Entry
            {
                Kind = change.Entry.Kind == ProjectActivityKind.Made ? RecentActivityKind.ProjectCreated
                    : change.Entry.Kind == ProjectActivityKind.Completed ? RecentActivityKind.ProjectCompleted
                    : change.Entry.Kind == ProjectActivityKind.Reopened ? RecentActivityKind.ProjectReopened
                    : RecentActivityKind.TargetFinishMoved,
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
        (long[] teamIds, DateTimeOffset from, string zone, ReadScope scope) = span;
        IQueryable<long> projectIds = db.Projects.Where(scope.Projects).Where(project => teamIds.Contains(project.TeamId)).Select(project => project.Id);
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
    private async Task<IReadOnlyList<RecentActivityItem>> ReadItemsAsync(IReadOnlyList<Line> lines, ReadScope scope, CancellationToken cancellationToken)
    {
        long[] taskEntryIds = IdsOf(RecentActivityKind.TaskCompleted, RecentActivityKind.MilestoneReached);
        long[] projectEntryIds = IdsOf(RecentActivityKind.MilestoneMoved, RecentActivityKind.ProjectCreated, RecentActivityKind.ProjectCompleted, RecentActivityKind.ProjectReopened, RecentActivityKind.TargetFinishMoved);
        long[] updateIds = IdsOf(RecentActivityKind.StatusUpdatePosted);
        long[] goalEntryIds = IdsOf(RecentActivityKind.GoalCreated, RecentActivityKind.GoalClosed);
        long[] goalUpdateIds = IdsOf(RecentActivityKind.GoalUpdated);
        List<TaskActivity> completions = await db.TaskActivities.AsNoTracking().Include(entry => entry.Actor).Include(entry => entry.Rule).Include(entry => entry.Task)
            .Where(entry => taskEntryIds.Contains(entry.Id)).ToListAsync(cancellationToken);
        List<ProjectActivity> changes = await db.ProjectActivities.AsNoTracking().Include(entry => entry.Actor).Include(entry => entry.Rule).Include(entry => entry.Project)
            .Where(entry => projectEntryIds.Contains(entry.Id)).ToListAsync(cancellationToken);
        List<StatusUpdate> updates = await db.StatusUpdates.AsNoTracking().Include(update => update.Author).Include(update => update.Project).Where(update => updateIds.Contains(update.Id)).ToListAsync(cancellationToken);
        List<GoalActivity> goals = await db.GoalActivities.AsNoTracking().Include(entry => entry.Actor).Include(entry => entry.Goal).Where(entry => goalEntryIds.Contains(entry.Id)).ToListAsync(cancellationToken);
        List<GoalStatusUpdate> goalUpdates = await db.GoalStatusUpdates.AsNoTracking().Include(update => update.Author).Include(update => update.Goal)
            .Where(update => goalUpdateIds.Contains(update.Id)).ToListAsync(cancellationToken);
        long[] milestoneIds = changes.Select(entry => entry.MilestoneId).OfType<long>().Distinct().ToArray();
        Dictionary<long, TaskItem> milestones = await db.Tasks.AsNoTracking().Where(task => milestoneIds.Contains(task.Id)).ToDictionaryAsync(task => task.Id, cancellationToken);
        IReadOnlySet<long> known = await db.ReadKnownRulesAsync(scope, completions.Select(entry => entry.RuleId).Concat(changes.Select(entry => entry.RuleId)), cancellationToken);
        Dictionary<long, long> projectOf = completions.Select(entry => entry.Task).Concat(milestones.Values).DistinctBy(task => task.Id).ToDictionary(task => task.Id, task => task.ProjectId);
        long[] projectIds = projectOf.Values.Distinct().ToArray();
        Dictionary<long, string> projectNames = await db.Projects.Where(scope.Projects).Where(project => projectIds.Contains(project.Id)).ToDictionaryAsync(project => project.Id, project => project.Name, cancellationToken);

        Dictionary<(RecentActivityKind, long), RecentActivityItem> items = completions.Select(entry => RecentActivityItem.FromTask(entry, IsKnown(entry.RuleId)))
            .Concat(changes.Select(ItemOf).OfType<RecentActivityItem>())
            .Concat(updates.Select(RecentActivityItem.FromUpdate))
            .Concat(goals.Select(RecentActivityItem.FromGoal))
            .Concat(goalUpdates.Select(RecentActivityItem.FromGoalUpdate))
            .ToDictionary(item => (item.Kind, item.EntryId));
        return lines.Where(line => items.ContainsKey((line.Kind, line.EntryId))).Select(line => InFull(items[(line.Kind, line.EntryId)], line)).ToList();

        long[] IdsOf(params RecentActivityKind[] kinds) => lines.Where(line => kinds.Contains(line.Kind)).Select(line => line.EntryId).ToArray();

        bool IsKnown(long? ruleId) => ruleId is { } id && known.Contains(id);

        RecentActivityItem? ItemOf(ProjectActivity entry)
        {
            if (entry.MilestoneId is not { } milestoneId)
                return RecentActivityItem.FromProject(entry, IsKnown(entry.RuleId));

            return milestones.TryGetValue(milestoneId, out TaskItem? milestone) ? RecentActivityItem.FromMove((entry, milestone), IsKnown(entry.RuleId)) : null;
        }

        RecentActivityItem InFull(RecentActivityItem item, Line line) =>
            item.Folding(line.Count, item.TaskId is { } taskId ? projectNames.GetValueOrDefault(projectOf[taskId]) : null);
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
