using System.Linq.Expressions;
using Hasana.Application.Calendar;
using Hasana.Application.Jobs;
using Hasana.Application.MyWork;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Filtering;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Tasks;
using Hasana.Infrastructure.People;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.MyWork;

internal sealed class MyWorkService(
    HasanaDbContext db,
    IVisibility visibility,
    ITaskRows rows,
    ITaskAccess access,
    IOwedAnswers owedAnswers,
    IWorkingCalendarService calendars,
    IMyTaskPlaces places,
    IMyTaskWaits waits,
    ICurrentSession session,
    IChangeActor actor,
    ITaskFiltering filtering,
    IStatusOwings owings,
    IJobQueue jobs,
    TimeProvider clock) : IMyWorkService, IMyTaskMoves, IMyTaskOrder
{
    public async Task<MyTasks> GetMyTasksAsync(MyTasksQuery query, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<OwedAnswer> owedQuery = await owedAnswers.QueryAskedAsync(scope.PersonId, cancellationToken);
        List<MyTaskSection> sections = await SectionsAsync(scope.PersonId, cancellationToken);
        Board board = (await ReadBoardAsync(scope, owedQuery, cancellationToken)).InGroups(sections);
        Expression<Func<TaskItem, bool>>? passes = await filtering.CompileAsync(new FilterRequest(query.Where, scope), cancellationToken);
        List<long> completed = board.Completed.OrderByDescending(pair => pair.Value).ThenByDescending(pair => pair.Key).Select(pair => pair.Key).ToList();
        IEnumerable<long> shown = board.YourMove.Concat(board.Waiting).Concat(completed.OrderBy(board.GroupOf));
        if (passes is not null)
        {
            HashSet<long> passing = (await db.Tasks.Where(task => board.Order.Contains(task.Id)).Where(passes).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
            shown = shown.Where(passing.Contains);
        }

        long[] pageIds = shown.Skip(Math.Max(query.Offset, 0)).Take(query.Count ?? int.MaxValue).ToArray();
        Dictionary<long, MyTaskRow> read = await ReadRowsAsync(board, pageIds, cancellationToken);
        List<MyTaskFold> folds = await db.MyTaskFolds.AsNoTracking().Where(fold => fold.PersonId == scope.PersonId).ToListAsync(cancellationToken);
        return new MyTasks([GroupOf(null), .. sections.Select(GroupOf)]);

        MyTaskGroup GroupOf(MyTaskSection? section) => MyTaskGroup.From(section, new MyTaskGroupReadout(
            RowsOf(board.YourMove, section),
            RowsOf(board.Waiting, section),
            RowsOf(completed, section),
            folds.Where(fold => fold.SectionId == section?.Id).Select(fold => fold.Kind).ToList()));

        List<MyTaskRow> RowsOf(IEnumerable<long> taskIds, MyTaskSection? section) => taskIds.Where(taskId => board.SectionOf.GetValueOrDefault(taskId) == section?.Id && read.ContainsKey(taskId))
            .Select(taskId => read[taskId])
            .ToList();
    }

    public async Task<IReadOnlyList<long>> ReadOrderAsync(CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<MyTaskSection> sections = await SectionsAsync(scope.PersonId, cancellationToken);
        Board board = (await ReadBoardAsync(scope, await owedAnswers.QueryAskedAsync(scope.PersonId, cancellationToken), cancellationToken)).InGroups(sections);
        return [.. board.YourMove.Union(board.Waiting).Union(board.Order).OrderBy(board.GroupOf)];
    }

    public async Task<WaitingTasks> GetWaitingTasksAsync(WaitingTasksQuery query, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Board board = await ReadBoardAsync(scope, await owedAnswers.QueryAskedAsync(scope.PersonId, cancellationToken), cancellationToken);
        IReadOnlyDictionary<long, DateTimeOffset> since = await waits.ReadSinceAsync(board.Waiting, cancellationToken);
        long[] listed = board.Waiting.Where(since.ContainsKey).OrderBy(taskId => since[taskId]).ThenBy(taskId => taskId).Take(Math.Max(query.Count, 0)).ToArray();
        Dictionary<long, MyTaskRow> read = await ReadRowsAsync(board, listed, cancellationToken);
        return new WaitingTasks(board.Waiting.Count, listed.Where(read.ContainsKey).Select(taskId => new WaitingTask(read[taskId], since[taskId])).ToList());
    }

    public async Task MoveAsync(MoveMyTaskForm form, CancellationToken cancellationToken)
    {
        if ((await MoveTogetherAsync(new MyTasksMove([form.TaskId], form), cancellationToken)).Count > 0)
            throw new RefusedException(Refusal.UnknownTask);
    }

    public async Task<IReadOnlyList<long>> MoveTogetherAsync(MyTasksMove move, CancellationToken cancellationToken)
    {
        long personId = actor.RequirePersonId();
        List<long> missing = [];
        await db.ChangeHoldingPersonAsync(personId, async () =>
        {
            ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
            List<MyTaskSection> sections = await SectionsAsync(personId, cancellationToken);
            Board board = (await ReadBoardAsync(scope, await owedAnswers.QueryAskedAsync(personId, cancellationToken), cancellationToken)).Among(sections);
            missing = move.TaskIds.Where(taskId => !board.Order.Contains(taskId)).ToList();
            if (missing.Count > 0)
                return;

            long? toSectionId = move.Place.SectionId;
            if (toSectionId is { } sectionId)
                sections.Require(sectionId);

            List<long> moving = move.TaskIds.Where(taskId => !move.ShouldLeaveThoseIn || board.SectionOf.GetValueOrDefault(taskId) != toSectionId).ToList();
            List<long> placed = moving.Where(taskId => board.YourMove.Contains(taskId) || board.Waiting.Contains(taskId)).ToList();
            if (placed.Count > 0)
                await places.ArrangeAsync(new Arrangement(personId, board.OrderAfter(placed, move.Place), board.Back.Except(move.ShouldKeepBack ? [] : placed).ToHashSet()), cancellationToken);

            foreach (long taskId in moving.Where(taskId => board.SectionOf.GetValueOrDefault(taskId) != toSectionId))
                await places.PutInAsync(new MyTaskPlace { PersonId = personId, TaskId = taskId, SectionId = toSectionId }, cancellationToken);

            await db.SaveChangesAsync(cancellationToken);
        });
        return missing;
    }

    public async Task<long> AddSectionAsync(NewMyTaskSectionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long personId = session.RequirePersonId();
        MyTaskSection? added = null;
        await db.ChangeHoldingPersonAsync(personId, async () =>
        {
            List<MyTaskSection> sections = await KeptSections(personId).ToListAsync(cancellationToken);
            RequireRoom(sections);
            added = new MyTaskSection { PersonId = personId, Name = form.Name.Trim() };
            PositionedList.Number(sections.Append(added));
            db.MyTaskSections.Add(added);
            await db.SaveChangesAsync(cancellationToken);
        });
        return added!.Id;
    }

    public Task RenameSectionAsync(RenameMyTaskSectionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return ChangeSectionsAsync(sections => sections.Require(form.SectionId).Rename(form.Name), cancellationToken);
    }

    public Task MoveSectionAsync(MoveMyTaskSectionForm form, CancellationToken cancellationToken) =>
        ChangeSectionsAsync(sections => sections.Move(sections.Require(form.SectionId), form.Places), cancellationToken);

    public async Task<IReadOnlyList<string>> RemoveSectionAsync(long sectionId, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        List<string> ruleNames = [];
        await db.ChangeHoldingPersonAsync(personId, async () =>
        {
            List<MyTaskSection> sections = await KeptSections(personId).ToListAsync(cancellationToken);
            MyTaskSection section = sections.Require(sectionId);
            if (!session.IsAgent)
            {
                ruleNames = await db.Rules.Of(RuleHolder.OfPerson(personId)).Naming(new NamedThings(RuleThing.MyTaskSection, [sectionId])).OrderBy(rule => rule.Position).ThenBy(rule => rule.Id)
                    .Select(rule => rule.Name).ToListAsync(cancellationToken);
            }

            DateTimeOffset now = clock.GetUtcNow();
            section.RemovedAt = now;
            PositionedList.Number(sections.Where(kept => kept != section));
            await jobs.EnqueueAtAsync(new MyTaskSectionExpiry(sectionId), now + MyTaskSection.UNDO_LIFETIME, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        });
        return ruleNames;
    }

    public Task RestoreSectionAsync(long sectionId, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        return db.ChangeHoldingPersonAsync(personId, async () =>
        {
            List<MyTaskSection> sections = await KeptSections(personId).ToListAsync(cancellationToken);
            if (sections.Any(kept => kept.Id == sectionId))
                return;

            MyTaskSection? removed = await db.MyTaskSections.SingleOrDefaultAsync(section => section.Id == sectionId && section.PersonId == personId, cancellationToken);
            if (removed?.CanRestore(clock.GetUtcNow()) != true)
                throw new RefusedException(Refusal.UndoExpired);

            RequireRoom(sections);
            removed.RemovedAt = null;
            sections.Insert(Math.Min(removed.Position - 1, sections.Count), removed);
            PositionedList.Number(sections);
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public Task SetFoldAsync(FoldMyTasksForm form, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        return db.ChangeHoldingPersonAsync(personId, async () =>
        {
            if (form.SectionId is { } sectionId)
                (await SectionsAsync(personId, cancellationToken)).Require(sectionId);

            bool isAsItStarts = form.IsOpen == form.Fold.IsOpenAtFirst();
            MyTaskFold? turned = await db.MyTaskFolds.SingleOrDefaultAsync(fold => fold.PersonId == personId && fold.SectionId == form.SectionId && fold.Kind == form.Fold, cancellationToken);
            if (turned is null == isAsItStarts)
                return;

            if (turned is null)
                db.MyTaskFolds.Add(new MyTaskFold { PersonId = personId, SectionId = form.SectionId, Kind = form.Fold });
            else
                db.MyTaskFolds.Remove(turned);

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

    /// <summary>Refuses another section beside <paramref name="sections" />, all the person keeps, when they are as many as a person may.</summary>
    private static void RequireRoom(IReadOnlyCollection<MyTaskSection> sections)
    {
        if (sections.Count >= MyTaskSection.MAX_PER_PERSON)
            throw new RefusedException(Refusal.TooManyMyTaskSections);
    }

    /// <summary>The person's own sections, in order, apart from the removed ones.</summary>
    private IQueryable<MyTaskSection> KeptSections(long personId) =>
        db.MyTaskSections.Where(section => section.PersonId == personId && section.RemovedAt == null).OrderBy(section => section.Position);

    private Task<List<MyTaskSection>> SectionsAsync(long personId, CancellationToken cancellationToken) => KeptSections(personId).AsNoTracking().ToListAsync(cancellationToken);

    /// <summary>Saves what <paramref name="change" /> does to the caller's own sections.</summary>
    private Task ChangeSectionsAsync(Action<List<MyTaskSection>> change, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        return db.ChangeHoldingPersonAsync(personId, async () =>
        {
            change(await KeptSections(personId).ToListAsync(cancellationToken));
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    /// <summary>When a task was closed at the earliest to still show as completed.</summary>
    private DateTimeOffset CompletedSince() => clock.GetUtcNow() - MyTaskPlace.COMPLETED_SPAN;

    /// <summary>The tasks assigned to the person, all of which they may read.</summary>
    private IQueryable<TaskItem> Assigned(ReadScope scope) => db.Tasks.Where(task => task.AssigneeId == scope.PersonId);

    private IQueryable<TaskItem> AssignedOpen(ReadScope scope) => Assigned(scope).Where(task => task.ClosedAt == null);

    private async Task<List<TodayAnswer>> ReadDueAnswersAsync(ReadScope scope, DateOnly today, CancellationToken cancellationToken)
    {
        IQueryable<OwedAnswer> answers = await owedAnswers.QueryAskedAsync(scope.PersonId, cancellationToken);
        List<OwedOnTask> read = await (
                from owed in OwedAnswer.ByKind(answers)
                where owed.DueDate == null || owed.DueDate <= today
                join task in db.Tasks.Where(scope.Tasks) on owed.TaskId equals task.Id
                orderby owed.DueDate == null, owed.DueDate, task.Id, owed.Kind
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

    /// <summary>The rows of the tasks with <paramref name="taskIds" />, all of <paramref name="board" />, by task, as My Tasks lists them.</summary>
    private async Task<Dictionary<long, MyTaskRow>> ReadRowsAsync(Board board, long[] taskIds, CancellationToken cancellationToken)
    {
        ReadScope scope = board.Reader;
        IQueryable<TaskItem> tasks = db.Tasks.Where(task => taskIds.Contains(task.Id));
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        IReadOnlyList<TaskRow> read = await rows.ReadRowsAsync(tasks, calendar.Today, cancellationToken);
        Dictionary<long, TaskPage> pages = (await db.ReadPagesOfReadableTasksAsync(scope, taskIds, cancellationToken)).ToDictionary(page => page.Id);
        ILookup<long, WaitedOn> waitsOn = await waits.ReadAsync(scope, read.Select(row => row.Id).Intersect(board.Waiting).ToList(), cancellationToken);
        IReadOnlySet<long> changeable = await access.FindChangeableAsync(tasks, cancellationToken);
        return read.ToDictionary(row => row.Id, row => MyTaskRow.From(row, ReadoutOf(row.Id)));

        MyTaskReadout ReadoutOf(long taskId)
        {
            TaskPage? page = pages.GetValueOrDefault(taskId);
            return new MyTaskReadout(scope.PersonId, page?.PageProjectId, page?.PageProjectName, board.Back.Contains(taskId) && !board.Completed.ContainsKey(taskId), board.Owed.GetValueOrDefault(taskId, []), waitsOn[taskId].ToList()) { CanChange = changeable.Contains(taskId) };
        }
    }

    /// <summary>The caller's open tasks by who must act, with those completed lately, in the order they keep them.</summary>
    private async Task<Board> ReadBoardAsync(ReadScope scope, IQueryable<OwedAnswer> owedQuery, CancellationToken cancellationToken)
    {
        DateTimeOffset since = CompletedSince();
        List<AssignedTask> assigned = await Assigned(scope).Where(task => task.ClosedAt == null || task.ClosedAt >= since)
            .Select(task => new AssignedTask(task.Id, task.AssignedAt ?? task.CreatedAt, task.ClosedAt))
            .ToListAsync(cancellationToken);
        Dictionary<long, DateTimeOffset> completed = assigned.Where(task => task.ClosedAt is not null).ToDictionary(task => task.Id, task => task.ClosedAt!.Value);
        Dictionary<long, DateTimeOffset> arrived = assigned.ToDictionary(task => task.Id, task => task.ArrivedAt);
        HashSet<long> waiting = (await AssignedOpen(scope).Where(TaskWaits.IS_WAITING_ON_OTHERS).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
        List<OwedAnswer> asked = await owedQuery.ToListAsync(cancellationToken);
        IReadOnlySet<long> readableOthers = await FindReadableAsync(scope, asked.Select(answer => answer.TaskId).Distinct().Where(taskId => !arrived.ContainsKey(taskId)).ToArray(), cancellationToken);
        List<OwedAnswer> answers = asked.Where(answer => arrived.ContainsKey(answer.TaskId) || readableOthers.Contains(answer.TaskId)).ToList();
        Dictionary<long, IReadOnlyList<OwedOfKind>> owed = OwedAnswer.ByKind(answers.AsQueryable())
            .OrderBy(ofKind => ofKind.DueDate == null).ThenBy(ofKind => ofKind.DueDate).ThenBy(ofKind => ofKind.Kind)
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
            scope,
            ordered,
            ordered.Where(taskId => owed.ContainsKey(taskId) || !(waiting.Contains(taskId) || completed.ContainsKey(taskId))).ToList(),
            ordered.Where(taskId => !owed.ContainsKey(taskId) && waiting.Contains(taskId)).ToList(),
            completed,
            owed,
            ordered.Where(taskId => kept.TryGetValue(taskId, out MyTaskPlace? place) && place.IsBack && place.Rank <= MyTaskPlace.RankOf(arrived[taskId])).ToHashSet(),
            kept.ToDictionary(pair => pair.Key, pair => pair.Value.HasLeft ? null : pair.Value.SectionId));

        long RankOf(long taskId) => Math.Min(kept.TryGetValue(taskId, out MyTaskPlace? place) ? place.Rank : long.MaxValue, MyTaskPlace.RankOf(arrived[taskId]));
    }

    /// <summary>Those of <paramref name="taskIds" /> the person may read.</summary>
    private async Task<IReadOnlySet<long>> FindReadableAsync(ReadScope scope, long[] taskIds, CancellationToken cancellationToken) =>
        taskIds.Length == 0 ? new HashSet<long>() : await db.Tasks.Where(scope.Tasks).Where(task => taskIds.Contains(task.Id)).Select(task => task.Id).ToHashSetAsync(cancellationToken);

    /// <summary>A task assigned to a person: when it was given to them, or created when that is not known, and when it was closed; null while it is open.</summary>
    private sealed record AssignedTask(long Id, DateTimeOffset ArrivedAt, DateTimeOffset? ClosedAt);

    /// <summary>What <paramref name="Reader" /> keeps on their My Tasks: all of it in <paramref name="Order" />, of which the other parts are some, <paramref name="Completed" /> by when each was closed.</summary>
    private sealed record Board(
        ReadScope Reader,
        List<long> Order,
        List<long> YourMove,
        List<long> Waiting,
        Dictionary<long, DateTimeOffset> Completed,
        Dictionary<long, IReadOnlyList<OwedOfKind>> Owed,
        HashSet<long> Back,
        Dictionary<long, long?> SectionOf)
    {
        private long[] GroupOrder { get; init; } = [];

        /// <summary>The board with its tasks group by group: those in none of <paramref name="sections" /> first, in Recently assigned, then each section's in turn.</summary>
        public Board InGroups(IEnumerable<MyTaskSection> sections)
        {
            Board grouped = Among(sections);
            return grouped with { YourMove = YourMove.OrderBy(grouped.GroupOf).ToList(), Waiting = Waiting.OrderBy(grouped.GroupOf).ToList() };
        }

        /// <summary>The board with the tasks in none of <paramref name="sections" /> in Recently assigned.</summary>
        public Board Among(IEnumerable<MyTaskSection> sections)
        {
            long[] order = sections.Select(section => section.Id).ToArray();
            return this with
            {
                GroupOrder = order,
                SectionOf = SectionOf.Where(pair => pair.Value is { } sectionId && order.Contains(sectionId)).ToDictionary(),
            };
        }

        /// <summary>The place among the groups of the one that holds the task with <paramref name="taskId" />; -1 for the first, Recently assigned.</summary>
        public int GroupOf(long taskId) => SectionOf.GetValueOrDefault(taskId) is { } sectionId ? Array.IndexOf(GroupOrder, sectionId) : -1;

        /// <summary>The order once the open tasks with <paramref name="taskIds" /> moved, one after another, to where <paramref name="form" /> says, with every other task as it stood.</summary>
        public List<long> OrderAfter(IReadOnlyList<long> taskIds, MoveMyTaskForm form)
        {
            List<long> order = Order.Where(taskId => !taskIds.Contains(taskId)).ToList();
            foreach (List<long> alike in new[] { YourMove, Waiting })
            {
                int place = form.IsOnTop ? order.FindIndex(IsInGroup) : form.BeforeTaskId is { } beforeId ? order.IndexOf(beforeId) : EndOfGroup(alike);
                order.InsertRange(place < 0 ? order.Count : place, taskIds.Where(alike.Contains));
            }

            return order;

            bool IsInGroup(long taskId) => SectionOf.GetValueOrDefault(taskId) == form.SectionId;

            int EndOfGroup(List<long> alike)
            {
                int last = order.FindLastIndex(taskId => IsInGroup(taskId) && alike.Contains(taskId));
                return last < 0 ? last : last + 1;
            }
        }
    }

    private sealed record LateItem(TaskItem Task, Team Team);
}
