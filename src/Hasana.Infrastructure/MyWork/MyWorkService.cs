using System.Linq.Expressions;
using Hasana.Application.Calendar;
using Hasana.Application.MyWork;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Filtering;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.MyWork;

internal sealed class MyWorkService(
    HasanaDbContext db,
    IVisibility visibility,
    ITaskRows rows,
    IOwedAnswers owedAnswers,
    IWorkingCalendarService calendars,
    IMyTaskPlaces places,
    IMyTaskWaits waits,
    ICurrentSession session,
    ITaskFiltering filtering,
    IStatusOwings owings,
    TimeProvider clock) : IMyWorkService
{
    public async Task<MyTasks> GetMyTasksAsync(MyTasksQuery query, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        IQueryable<OwedAnswer> owedQuery = await owedAnswers.QueryAsync(scope.PersonId, cancellationToken);
        List<MyTaskSection> sections = await SectionsAsync(scope.PersonId, cancellationToken);
        Board board = (await ReadBoardAsync(scope, owedQuery, cancellationToken)).InGroups(sections);
        DateTimeOffset since = CompletedSince();
        Expression<Func<TaskItem, bool>>? passes = await filtering.CompileAsync(new FilterRequest(query.Where, scope), cancellationToken);
        IQueryable<TaskItem> passing = db.Tasks.Where(scope.Tasks);
        if (passes is not null)
            passing = passing.Where(passes);

        List<long> completed = await passing.Where(task => task.AssigneeId == scope.PersonId && task.ClosedAt >= since)
            .OrderByDescending(task => task.ClosedAt).ThenByDescending(task => task.Id)
            .Select(task => task.Id)
            .ToListAsync(cancellationToken);
        IQueryable<TaskItem> shown = passing
            .Where(task => (task.AssigneeId == scope.PersonId && (task.ClosedAt == null || task.ClosedAt >= since))
                           || (task.ClosedAt == null && owedQuery.Any(answer => answer.TaskId == task.Id)));
        HashSet<long> eligible = (await shown.Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
        long[] pageIds = board.YourMove.Concat(board.Waiting).Concat(completed.OrderBy(board.GroupOf)).Where(eligible.Contains)
            .Skip(Math.Max(query.Offset, 0)).Take(query.Count ?? int.MaxValue).ToArray();
        IQueryable<TaskItem> onPage = shown.Where(task => pageIds.Contains(task.Id));
        Dictionary<long, TaskRow> read = (await rows.ReadRowsAsync(onPage, calendar.Today, cancellationToken)).ToDictionary(row => row.Id);
        Dictionary<long, TaskPage> pages = (await db.ReadTaskPagesAsync(scope, onPage, cancellationToken)).ToDictionary(page => page.Id);
        ILookup<long, WaitedOn> waitsOn = await waits.ReadAsync(scope, board.Waiting.Where(read.ContainsKey).ToList(), cancellationToken);
        List<MyTaskFold> folds = await db.MyTaskFolds.AsNoTracking().Where(fold => fold.PersonId == scope.PersonId).ToListAsync(cancellationToken);
        return new MyTasks([GroupOf(null), .. sections.Select(GroupOf)]);

        MyTaskGroup GroupOf(MyTaskSection? section) => MyTaskGroup.From(section, new MyTaskGroupReadout(
            RowsOf(board.YourMove, section),
            RowsOf(board.Waiting, section),
            RowsOf(completed, section),
            folds.Where(fold => fold.SectionId == section?.Id).Select(fold => fold.Kind).ToList()));

        List<MyTaskRow> RowsOf(IEnumerable<long> taskIds, MyTaskSection? section) => taskIds.Where(taskId => board.SectionOf.GetValueOrDefault(taskId) == section?.Id && read.ContainsKey(taskId))
            .Select(taskId => MyTaskRow.From(read[taskId], ReadoutOf(taskId)))
            .ToList();

        MyTaskReadout ReadoutOf(long taskId)
        {
            TaskPage? page = pages.GetValueOrDefault(taskId);
            return new MyTaskReadout(scope.PersonId, page?.PageProjectId, page?.PageProjectName, board.Back.Contains(taskId), board.Owed.GetValueOrDefault(taskId, []), waitsOn[taskId].ToList());
        }
    }

    public async Task<WaitingTasks> GetWaitingTasksAsync(WaitingTasksQuery query, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        Board board = await ReadBoardAsync(scope, await owedAnswers.QueryAsync(scope.PersonId, cancellationToken), cancellationToken);
        IReadOnlyDictionary<long, DateTimeOffset> since = await waits.ReadSinceAsync(board.Waiting, cancellationToken);
        long[] listed = board.Waiting.Where(since.ContainsKey).OrderBy(taskId => since[taskId]).ThenBy(taskId => taskId).Take(Math.Max(query.Count, 0)).ToArray();
        IQueryable<TaskItem> shown = db.Tasks.Where(scope.Tasks).Where(task => listed.Contains(task.Id));
        Dictionary<long, TaskRow> read = (await rows.ReadRowsAsync(shown, calendar.Today, cancellationToken)).ToDictionary(row => row.Id);
        Dictionary<long, TaskPage> pages = (await db.ReadTaskPagesAsync(scope, shown, cancellationToken)).ToDictionary(page => page.Id);
        ILookup<long, WaitedOn> waitsOn = await waits.ReadAsync(scope, listed, cancellationToken);
        return new WaitingTasks(board.Waiting.Count, listed.Where(read.ContainsKey)
            .Select(taskId => new WaitingTask(MyTaskRow.From(read[taskId], ReadoutOf(taskId)), since[taskId]))
            .ToList());

        MyTaskReadout ReadoutOf(long taskId)
        {
            TaskPage? page = pages.GetValueOrDefault(taskId);
            return new MyTaskReadout(scope.PersonId, page?.PageProjectId, page?.PageProjectName, false, [], waitsOn[taskId].ToList());
        }
    }

    public Task MoveAsync(MoveMyTaskForm form, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        return db.ChangeHoldingPersonAsync(personId, async () =>
        {
            ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
            Board board = await ReadBoardAsync(scope, await owedAnswers.QueryAsync(personId, cancellationToken), cancellationToken);
            List<long> order = board.YourMove.ToList();
            if (!order.Remove(form.TaskId))
                throw new RefusedException(Refusal.UnknownTask);
            if (form.SectionId is { } sectionId && !await db.MyTaskSections.AnyAsync(section => section.Id == sectionId && section.PersonId == personId, cancellationToken))
                throw new RefusedException(Refusal.UnknownSection);

            int before = form.BeforeTaskId is { } beforeId ? order.IndexOf(beforeId) : board.EndOf(order, form.SectionId);
            order.Insert(before < 0 ? order.Count : before, form.TaskId);
            await places.ArrangeAsync(new Arrangement(personId, order, board.Back.Where(taskId => taskId != form.TaskId).ToHashSet()), cancellationToken);
            MyTaskPlace moved = await db.MyTaskPlaces.SingleAsync(place => place.PersonId == personId && place.TaskId == form.TaskId, cancellationToken);
            moved.PutIn(form.SectionId);
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task<long> AddSectionAsync(NewMyTaskSectionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long personId = session.RequirePersonId();
        MyTaskSection? added = null;
        await db.ChangeHoldingPersonAsync(personId, async () =>
        {
            int place = await db.MyTaskSections.Where(section => section.PersonId == personId).NextPlaceAsync(cancellationToken);
            added = new MyTaskSection { PersonId = personId, Name = form.Name.Trim(), Position = place };
            db.MyTaskSections.Add(added);
            await db.SaveChangesAsync(cancellationToken);
        });
        return added!.Id;
    }

    public Task RenameSectionAsync(RenameMyTaskSectionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long personId = session.RequirePersonId();
        return db.ChangeHoldingPersonAsync(personId, async () =>
        {
            MyTaskSection section = await OwnSectionAsync(personId, form.SectionId, cancellationToken);
            section.Name = form.Name.Trim();
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public Task RemoveSectionAsync(long sectionId, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        return db.ChangeHoldingPersonAsync(personId, async () =>
        {
            MyTaskSection section = await OwnSectionAsync(personId, sectionId, cancellationToken);
            foreach (MyTaskPlace place in await db.MyTaskPlaces.Where(place => place.SectionId == sectionId).ToListAsync(cancellationToken))
                place.PutIn(null);

            db.MyTaskSections.Remove(section);
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public Task SetFoldAsync(FoldMyTasksForm form, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        return db.ChangeHoldingPersonAsync(personId, async () =>
        {
            if (form.SectionId is { } sectionId)
                await OwnSectionAsync(personId, sectionId, cancellationToken);

            MyTaskFold? open = await db.MyTaskFolds.SingleOrDefaultAsync(fold => fold.PersonId == personId && fold.SectionId == form.SectionId && fold.Kind == form.Fold, cancellationToken);
            if (open is null == !form.IsOpen)
                return;

            if (open is null)
                db.MyTaskFolds.Add(new MyTaskFold { PersonId = personId, SectionId = form.SectionId, Kind = form.Fold });
            else
                db.MyTaskFolds.Remove(open);

            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task<TodayView> GetTodayAsync(CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        DateOnly today = calendar.Today;
        List<TaskItem> due = await AssignedOpen(scope).AsNoTracking()
            .Where(task => task.DueDate <= today && !db.OpenDueDatePauses.Any(pause => pause.TaskId == task.Id))
            .OrderBy(task => task.DueDate).ThenBy(task => task.Id)
            .ToListAsync(cancellationToken);
        return TodayView.From(due, new TodayReadout(
            today,
            await ReadDueAnswersAsync(scope, today, cancellationToken),
            await ReadLateIntakeAsync(scope, calendar, cancellationToken),
            await ReadOwedStatusUpdatesAsync(scope, calendar, cancellationToken)));
    }

    /// <summary>The person's own sections, in order.</summary>
    private Task<List<MyTaskSection>> SectionsAsync(long personId, CancellationToken cancellationToken) =>
        db.MyTaskSections.AsNoTracking().Where(section => section.PersonId == personId).OrderBy(section => section.Position).ToListAsync(cancellationToken);

    /// <summary>When a task was closed at the earliest to still show as completed.</summary>
    private DateTimeOffset CompletedSince() => clock.GetUtcNow() - MyTaskPlace.COMPLETED_SPAN;

    private IQueryable<TaskItem> Assigned(ReadScope scope) => db.Tasks.Where(scope.Tasks).Where(task => task.AssigneeId == scope.PersonId);

    private IQueryable<TaskItem> AssignedOpen(ReadScope scope) => Assigned(scope).Where(task => task.ClosedAt == null);

    private async Task<List<TodayAnswer>> ReadDueAnswersAsync(ReadScope scope, DateOnly today, CancellationToken cancellationToken)
    {
        IQueryable<OwedAnswer> answers = await owedAnswers.QueryAsync(scope.PersonId, cancellationToken);
        List<OwedOnTask> read = await (
                from owed in OwedAnswer.ByKind(answers)
                where owed.DueDate <= today
                join task in db.Tasks.Where(scope.Tasks) on owed.TaskId equals task.Id
                orderby owed.DueDate, task.Id, owed.Kind
                select new OwedOnTask(task.Id, task.Name, new OwedOfKind(owed.Kind, owed.Count, owed.DueDate)))
            .ToListAsync(cancellationToken);
        return read.Select(owed => TodayAnswer.From(owed, today)).ToList();
    }

    /// <summary>The Status updates the caller owes, as Project owner or, for a project with none, as one asked to act for its owning team.</summary>
    private async Task<List<TodayStatusUpdate>> ReadOwedStatusUpdatesAsync(ReadScope scope, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        long[] routed = await db.ReadRoutedTeamsAsync(scope.PersonId, cancellationToken);
        IQueryable<Project> owed = db.Projects.AsNoTracking().Where(scope.Projects)
            .Where(project => project.OwnerId == scope.PersonId || (project.OwnerId == null && routed.Contains(project.TeamId)));
        IReadOnlyList<ProjectOwing> owing = await owings.ReadAsync(owed, calendar, cancellationToken);
        return owing.OrderBy(item => item.Owing.DueDate).ThenBy(item => item.Project.Id)
            .Select(item => new TodayStatusUpdate(item.Project.Id, item.Project.Name, item.Owing.DueDate, item.Owing.IsLate))
            .ToList();
    }

    private async Task<List<TodayIntakeItem>> ReadLateIntakeAsync(ReadScope scope, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        List<Team> teams = await db.TeamMemberships.AsNoTracking()
            .Where(membership => membership.PersonId == scope.PersonId && TeamRoutingExtensions.ADDRESSED_ROLES.Contains(membership.Role))
            .Select(membership => membership.Team)
            .ToListAsync(cancellationToken);
        List<LateItem> late = [];
        foreach (Team team in teams)
        {
            DateTimeOffset before = calendar.WaitedLongerThan(team.TriageTargetWorkingDays);
            List<TaskItem> waiting = await db.Tasks.AsNoTracking().Where(scope.Tasks).Where(TaskItem.IS_IN_INTAKE)
                .Where(task => task.AssigneeTeamId == team.Id && task.IntakeEnteredAt < before)
                .ToListAsync(cancellationToken);
            late.AddRange(waiting.Select(task => new LateItem(task, team)));
        }

        return late.OrderBy(item => item.Task.IntakeEnteredAt).ThenBy(item => item.Task.Id)
            .Select(item => TodayIntakeItem.From(item.Task, item.Team))
            .ToList();
    }

    /// <summary>The caller's open tasks by who must act, in the order they keep them.</summary>
    private async Task<Board> ReadBoardAsync(ReadScope scope, IQueryable<OwedAnswer> owedQuery, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> mine = AssignedOpen(scope);
        DateTimeOffset since = CompletedSince();
        Dictionary<long, DateTimeOffset> arrived = await mine.ToDictionaryAsync(task => task.Id, task => task.AssignedAt ?? task.CreatedAt, cancellationToken);
        HashSet<long> waiting = (await mine.Where(TaskWaits.IS_WAITING_ON_OTHERS).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
        List<OwedAnswer> answers = await owedQuery.Where(answer => db.Tasks.Where(scope.Tasks).Any(task => task.Id == answer.TaskId)).ToListAsync(cancellationToken);
        Dictionary<long, IReadOnlyList<OwedOfKind>> owed = OwedAnswer.ByKind(answers.AsQueryable())
            .OrderBy(ofKind => ofKind.DueDate).ThenBy(ofKind => ofKind.Kind)
            .AsEnumerable()
            .GroupBy(ofKind => ofKind.TaskId, ofKind => new OwedOfKind(ofKind.Kind, ofKind.Count, ofKind.DueDate))
            .ToDictionary(onTask => onTask.Key, IReadOnlyList<OwedOfKind> (onTask) => onTask.ToList());
        foreach (IGrouping<long, OwedAnswer> onTask in answers.GroupBy(answer => answer.TaskId))
        {
            DateTimeOffset askedAt = onTask.Max(answer => answer.AskedAt);
            if (!arrived.TryGetValue(onTask.Key, out DateTimeOffset at) || askedAt > at)
                arrived[onTask.Key] = askedAt;
        }

        Dictionary<long, MyTaskPlace> kept = await db.MyTaskPlaces.AsNoTracking()
            .Where(place => place.PersonId == scope.PersonId && db.Tasks.Any(task => task.Id == place.TaskId && (task.ClosedAt == null || task.ClosedAt >= since)))
            .ToDictionaryAsync(place => place.TaskId, cancellationToken);
        List<long> ordered = arrived.Keys.OrderBy(RankOf).ThenByDescending(taskId => taskId).ToList();
        return new Board(
            ordered.Where(taskId => owed.ContainsKey(taskId) || !waiting.Contains(taskId)).ToList(),
            ordered.Where(taskId => !owed.ContainsKey(taskId) && waiting.Contains(taskId)).ToList(),
            owed,
            ordered.Where(taskId => kept.TryGetValue(taskId, out MyTaskPlace? place) && place.IsBack && place.Rank <= MyTaskPlace.RankOf(arrived[taskId])).ToHashSet(),
            kept.ToDictionary(pair => pair.Key, pair => pair.Value.HasLeft ? null : pair.Value.SectionId));

        long RankOf(long taskId) => Math.Min(kept.TryGetValue(taskId, out MyTaskPlace? place) ? place.Rank : long.MaxValue, MyTaskPlace.RankOf(arrived[taskId]));
    }

    private async Task<MyTaskSection> OwnSectionAsync(long personId, long sectionId, CancellationToken cancellationToken) =>
        await db.MyTaskSections.SingleOrDefaultAsync(section => section.Id == sectionId && section.PersonId == personId, cancellationToken)
        ?? throw new RefusedException(Refusal.UnknownSection);

    private sealed record Board(List<long> YourMove, List<long> Waiting, Dictionary<long, IReadOnlyList<OwedOfKind>> Owed, HashSet<long> Back, Dictionary<long, long?> SectionOf)
    {
        private long[] GroupOrder { get; init; } = [];

        /// <summary>The board with its tasks group by group: those in none of <paramref name="sections" /> first, in Recently assigned, then each section's in turn.</summary>
        public Board InGroups(IEnumerable<MyTaskSection> sections)
        {
            long[] order = sections.Select(section => section.Id).ToArray();
            Board grouped = this with
            {
                GroupOrder = order,
                SectionOf = SectionOf.Where(pair => pair.Value is { } sectionId && order.Contains(sectionId)).ToDictionary(),
            };
            return grouped with { YourMove = YourMove.OrderBy(grouped.GroupOf).ToList(), Waiting = Waiting.OrderBy(grouped.GroupOf).ToList() };
        }

        /// <summary>The place among the groups of the one that holds the task with <paramref name="taskId" />; -1 for the first, Recently assigned.</summary>
        public int GroupOf(long taskId) => SectionOf.GetValueOrDefault(taskId) is { } sectionId ? Array.IndexOf(GroupOrder, sectionId) : -1;

        /// <summary>Where in <paramref name="order" />, every task that is the person's move, a task goes to stand last in <paramref name="sectionId" />'s group; -1 for the end.</summary>
        public int EndOf(List<long> order, long? sectionId)
        {
            int last = order.FindLastIndex(taskId => SectionOf.GetValueOrDefault(taskId) == sectionId);
            return last < 0 ? -1 : last + 1;
        }
    }

    private sealed record LateItem(TaskItem Task, Team Team);
}
