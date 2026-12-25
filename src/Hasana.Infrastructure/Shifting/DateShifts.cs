using System.Runtime.CompilerServices;
using Hasana.Application.Calendar;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Shifting;

internal sealed class DateShifts(HasanaDbContext db, IWorkChanges changes, ITaskAccess tasks, IVisibility visibility, IActivityLog activity, IDateChangeRecorder recorder, INoticeProducer notices, IWorkingCalendarService calendars, IChangeActor actor, TimeProvider clock) : IDateShifts
{
    /// <summary>The walk down the dependencies from the tasks with ids <c>{0}</c>, each reached task with how many steps from them, stopping a step past <c>{1}</c>.</summary>
    private const string DOWNSTREAM = """
        WITH RECURSIVE downstream(id, depth) AS (
            SELECT blocked_task_id, 1 FROM dependencies WHERE blocking_task_id = ANY({0})
            UNION
            SELECT link.blocked_task_id, downstream.depth + 1 FROM dependencies link JOIN downstream ON link.blocking_task_id = downstream.id WHERE downstream.depth <= {1})

        """;

    public DateChangeTicket? IssueTicket(bool isNoticeHeld) =>
        actor.PersonId is { } personId ? new DateChangeTicket(Guid.NewGuid(), personId, clock.GetUtcNow() + DateChangeTicket.UNDO_LIFETIME, isNoticeHeld) : null;

    public Task ChangeWithDependentsAsync(ShiftRoots roots, Func<HeldDownstream?, Task> decide, CancellationToken cancellationToken) =>
        changes.ChangeTogetherAsync(async () =>
        {
            long[] pushed = await roots.FindPushedLater();
            if (pushed.Length == 0)
            {
                await changes.ChangeTasksAsync(roots.TaskIds, () => decide(null), cancellationToken);
                return;
            }

            long[] downstream = await WalkAsync(pushed, cancellationToken);
            await changes.ChangeTasksAsync(roots.TaskIds.Union(downstream).ToArray(), async () =>
            {
                await RequireNoNewDependentsAsync(pushed, downstream, cancellationToken);
                await decide(new HeldDownstream(downstream));
            }, cancellationToken);
        }, cancellationToken);

    public async Task<ShiftList> ShiftAsync(ShiftCause cause, CancellationToken cancellationToken)
    {
        List<long> conflicts = [.. cause.Moved.Keys];
        ShiftList shifted = await ShiftDependentsAsync(cause, conflicts, cancellationToken);
        await TellConflictsAsync(cause.Ticket, conflicts, cancellationToken);
        return shifted;
    }

    /// <summary>The dependents <paramref name="cause" /> moved and those it kept, adding to <paramref name="conflicts" /> the kept ones whose assignees are told.</summary>
    private async Task<ShiftList> ShiftDependentsAsync(ShiftCause cause, List<long> conflicts, CancellationToken cancellationToken)
    {
        long[] roots = cause.Moved.Where(pair => pair.Value.IsLater).Select(pair => pair.Key).Concat(cause.Links.Select(link => link.BlockedTaskId)).Distinct().ToArray();
        if (roots.Length == 0)
            return ShiftList.EMPTY;

        IReadOnlyList<long> downstream = cause.Downstream?.TaskIds ?? await HoldDownstreamAsync(roots, cancellationToken);
        if (cause.Links.Count == 0 && downstream.Count == 0)
            return ShiftList.EMPTY;

        await changes.SaveSoFarAsync(cancellationToken);

        long[] ids = roots.Union(cause.Links.Select(link => link.BlockingTaskId)).Union(downstream).ToArray();
        Dictionary<long, TaskItem> reached = await db.Tasks.Include(task => task.Project).Where(task => ids.Contains(task.Id)).ToDictionaryAsync(task => task.Id, cancellationToken);
        ILookup<long, Dependency> blockingLinks = (await db.Dependencies.AsNoTracking()
            .Where(link => ids.Contains(link.BlockedTaskId) && ids.Contains(link.BlockingTaskId)).ToListAsync(cancellationToken)).ToLookup(link => link.BlockedTaskId);
        ShiftRun run = new(cause, reached, blockingLinks)
        {
            Calendar = await calendars.ReadCalendarAsync(clock, cancellationToken),
            Paused = (await db.OpenDueDatePauses.Where(pause => ids.Contains(pause.TaskId)).Select(pause => pause.TaskId).ToListAsync(cancellationToken)).ToHashSet(),
            Readable = await ReadableAsync(ids, cancellationToken),
            Changeable = (await tasks.ReadDateRightsAsync(db.Tasks.Where(task => ids.Contains(task.Id)), null, cancellationToken)).Where(right => right.CanChange).Select(right => right.TaskId).ToHashSet(),
        };

        List<MadeDateChange> made = [];
        foreach (TaskItem task in run.InOrder())
        {
            if (cause.Moved.ContainsKey(task.Id) || TaskSpan.Of(task) is not { } span || run.PullOn(task, span) is not { } pull)
                continue;

            if (cause.Fixed.Contains(task.Id))
            {
                if (pull.OverlapDays > 0 && !task.IsClosed)
                    run.Conflicts.Add(task.Id);

                continue;
            }

            if (KeptReason(task, run) is { } reason)
            {
                if (pull.OverlapDays > 0)
                    run.Keep(pull, reason);

                continue;
            }

            made.Add(Shift(pull, run));
        }

        await recorder.RecordAsync(made, cancellationToken);
        conflicts.AddRange(run.Conflicts);
        return new ShiftList(made.Select(item => ShiftedTask.From(item.Task, item.Due)).ToList(), run.Kept);
    }

    /// <summary>
    ///     The Date change that moves the task <paramref name="pull" /> pulls, as a push, with the activity entries it writes. Its entry names the task moved by hand or by a Rule
    ///     at the head of the chain, or, for a shift a new link started, the task it names for that link.
    /// </summary>
    private MadeDateChange Shift(ShiftRun.Pull pull, ShiftRun run)
    {
        TaskItem task = pull.Blocked;
        TaskItem? movedByHand = pull.IsLinked ? null : run.MovedByHand.GetValueOrDefault(pull.Blocking.Id);
        if (movedByHand is not null)
            run.MovedByHand[task.Id] = movedByHand;

        TaskItem reason = movedByHand ?? pull.Blocking;
        DateChange? change = run.Cause.Ticket?.ChangeOf(task.Id);
        DateOnly? originalBefore = task.OriginalDueDate;
        run.Moved[task.Id] = TaskSpan.Of(task);
        DueDateChange due = task.ShiftDates(pull.WorkingDays, run.Calendar);
        if (change is not null)
        {
            change.OriginalDueDateBefore = originalBefore;
            change.Due = new DateMove(due.From, due.To);
            change.Start = due.Start;
            change.IsShift = true;
            change.DidCountPush = !task.IsMilestone;
            change.ShouldTellRequester = due.ShouldTellRequester;
            change.DidPassRequested = due.DidPassRequested;
        }

        ActivityKind kind = pull.IsLinked ? ActivityKind.DueDateShiftedByLink : ActivityKind.DueDateShifted;
        List<TaskActivity> entries = [activity.Record(task, new ActivityChange(kind, due.From.ToIsoDate(), due.To.ToIsoDate(), reason.Id, reason.Name))];
        if (activity.RecordStartMoved(task, due.Start) is { } started)
            entries.Add(started);

        return new MadeDateChange(task, due, change, entries);
    }

    /// <summary>
    ///     Tells the assignees of the tasks with <paramref name="conflictIds" /> that the change of <paramref name="ticket" /> left them in conflict, or, while
    ///     the ticket holds its notices, holds them under its token until its changes are closed, end or are undone.
    /// </summary>
    private async Task TellConflictsAsync(DateChangeTicket? ticket, IReadOnlyList<long> conflictIds, CancellationToken cancellationToken)
    {
        if (conflictIds.Count == 0)
            return;

        if (ticket is { IsNoticeHeld: true } holding)
        {
            db.HeldConflicts.AddRange(conflictIds.Distinct().Select(id => new HeldConflict { Token = holding.Token, TaskId = id }));
            return;
        }

        await changes.SaveSoFarAsync(cancellationToken);
        await notices.ProduceLeftInConflictAsync(conflictIds, cancellationToken);
    }

    /// <summary>Why <paramref name="task" />, which a shift would move, keeps its dates; null when it moves.</summary>
    private static ShiftKeptReason? KeptReason(TaskItem task, ShiftRun run)
    {
        if (!run.Readable.Contains(task.Id))
            return ShiftKeptReason.NoRight;

        if (task.IsClosed)
            return ShiftKeptReason.Closed;

        if (run.Paused.Contains(task.Id))
            return ShiftKeptReason.Paused;

        if (task.Project.ShiftMode == ShiftMode.None)
            return ShiftKeptReason.ShiftModeNone;

        return run.Changeable.Contains(task.Id) ? null : ShiftKeptReason.NoRight;
    }

    private async Task<HashSet<long>> ReadableAsync(long[] ids, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return (await db.Tasks.Where(scope.Tasks).Where(task => ids.Contains(task.Id)).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    /// <summary>The ids of the tasks downstream of <paramref name="rootIds" />, held within the open change, for a change that did not hold them before it moved.</summary>
    private async Task<long[]> HoldDownstreamAsync(long[] rootIds, CancellationToken cancellationToken)
    {
        long[] downstream = await WalkAsync(rootIds, cancellationToken);
        if (downstream.Length == 0)
            return [];

        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM tasks WHERE id = ANY({downstream}) ORDER BY id FOR NO KEY UPDATE", cancellationToken);
        await RequireNoNewDependentsAsync(rootIds, downstream, cancellationToken);
        return downstream;
    }

    /// <summary>
    ///     The ids of every task downstream of <paramref name="rootIds" />, none when no task waits on them; refuses with
    ///     <see cref="Refusal.TooManyDependentsToShift" /> past the limits of <see cref="HeldDownstream" />.
    /// </summary>
    private async Task<long[]> WalkAsync(long[] rootIds, CancellationToken cancellationToken)
    {
        if (!await db.Dependencies.AnyAsync(link => rootIds.Contains(link.BlockingTaskId), cancellationToken))
            return [];

        FormattableString walk = FormattableStringFactory.Create(DOWNSTREAM + """SELECT id AS "Id", max(depth) AS "Depth" FROM downstream GROUP BY id LIMIT {2}""",
            rootIds, HeldDownstream.MAX_DEPTH, HeldDownstream.MAX_TASKS + 1);
        List<ReachedTask> reached = await db.Database.SqlQuery<ReachedTask>(walk).ToListAsync(cancellationToken);
        if (reached.Count > HeldDownstream.MAX_TASKS || reached.Any(task => task.Depth > HeldDownstream.MAX_DEPTH))
            throw new RefusedException(Refusal.TooManyDependentsToShift);

        return reached.Select(task => task.Id).ToArray();
    }

    /// <summary>Makes the change run again when a task started waiting downstream of <paramref name="rootIds" /> after <paramref name="held" /> was walked.</summary>
    private async Task RequireNoNewDependentsAsync(long[] rootIds, long[] held, CancellationToken cancellationToken)
    {
        FormattableString check = FormattableStringFactory.Create("""SELECT EXISTS (""" + DOWNSTREAM + """SELECT 1 FROM downstream WHERE id <> ALL({2})) AS "Value" """,
            rootIds, HeldDownstream.MAX_DEPTH, held);
        if (await db.Database.SqlQuery<bool>(check).SingleAsync(cancellationToken))
            throw new DbUpdateConcurrencyException($"Shifting found new dependents of TaskIds={string.Join(',', rootIds)} while holding them");
    }

    /// <summary>One task the walk down the dependencies reached, with the most steps it took to reach it.</summary>
    private sealed record ReachedTask(long Id, int Depth);

    /// <summary>One shift as it runs: the tasks it reaches, what holds them, and what it has moved and kept so far.</summary>
    private sealed class ShiftRun(ShiftCause cause, Dictionary<long, TaskItem> tasks, ILookup<long, Dependency> blockingLinks)
    {
        public ShiftCause Cause { get; } = cause;

        public required WorkingCalendar Calendar { get; init; }

        /// <summary>The ids of the tasks in a Due date pause.</summary>
        public required HashSet<long> Paused { get; init; }

        /// <summary>The ids of the tasks the caller may read.</summary>
        public required HashSet<long> Readable { get; init; }

        /// <summary>The ids of the open tasks with a Due date whose dates the caller may change.</summary>
        public required HashSet<long> Changeable { get; init; }

        /// <summary>The spans before the move of the tasks moved so far, by hand, by a Rule or by the shift.</summary>
        public Dictionary<long, TaskSpan?> Moved { get; } = cause.Moved.ToDictionary(pair => pair.Key, pair => pair.Value.Before);

        /// <summary>The task moved by hand or by a Rule that each task moved so far moved because of, by the moved task's id.</summary>
        public Dictionary<long, TaskItem> MovedByHand { get; } = cause.Moved.Keys.Where(tasks.ContainsKey).ToDictionary(id => id, id => tasks[id]);

        public List<KeptTask> Kept { get; } = [];

        /// <summary>The ids of the kept tasks whose assignees are told they are left in conflict: open ones that a move, not a new link, pulls.</summary>
        public List<long> Conflicts { get; } = [];

        /// <summary>Lists the task <paramref name="pull" /> would move as kept for <paramref name="reason" />, unnamed when the caller may not read it.</summary>
        public void Keep(Pull pull, ShiftKeptReason reason)
        {
            TaskItem task = pull.Blocked;
            Kept.Add(Readable.Contains(task.Id) ? KeptTask.From(task, reason) : KeptTask.Unreadable(reason));
            if (reason != ShiftKeptReason.Closed && !pull.IsLinked)
                Conflicts.Add(task.Id);
        }

        /// <summary>Every task reached, each after every task it waits on.</summary>
        public IEnumerable<TaskItem> InOrder()
        {
            Dictionary<long, int> waits = tasks.Keys.ToDictionary(id => id, id => blockingLinks[id].Count(link => tasks.ContainsKey(link.BlockingTaskId)));
            ILookup<long, long> dependents = blockingLinks.SelectMany(links => links).ToLookup(link => link.BlockingTaskId, link => link.BlockedTaskId);
            Queue<long> ready = new(waits.Where(pair => pair.Value == 0).Select(pair => pair.Key).Order());
            while (ready.TryDequeue(out long id))
            {
                yield return tasks[id];
                foreach (long dependent in dependents[id].Where(waits.ContainsKey))
                {
                    if (--waits[dependent] == 0)
                        ready.Enqueue(dependent);
                }
            }
        }

        /// <summary>The strongest pull on <paramref name="task" /> with <paramref name="span" /> from the tasks it waits on that moved or were just linked, under its project's Shift mode; null when none moves it.</summary>
        public Pull? PullOn(TaskItem task, TaskSpan span)
        {
            Pull? strongest = null;
            int overlap = 0;
            foreach (Dependency link in blockingLinks[task.Id])
            {
                TaskItem blocking = tasks[link.BlockingTaskId];
                bool isLinked = Cause.Links.Any(added => added.BlockingTaskId == link.BlockingTaskId && added.BlockedTaskId == link.BlockedTaskId);
                if (TaskSpan.Of(blocking) is not { } after || !Moved.TryGetValue(blocking.Id, out TaskSpan? before) && !isLinked)
                    continue;

                ShiftPull shiftPull = new(link.Type, isLinked ? null : before, after, span);
                int days = shiftPull.WorkingDays(task.Project.ShiftMode, Calendar);
                if (days == 0)
                    continue;

                overlap = Math.Max(overlap, shiftPull.OverlapDays(Calendar));
                if (days > (strongest?.WorkingDays ?? 0))
                    strongest = new Pull(task, blocking, days, isLinked);
            }

            return strongest is null ? null : strongest with { OverlapDays = overlap };
        }

        /// <summary>The blocking task that moves a blocked task furthest, by how many Working days, whether it was just linked, and the most Working days the blocked task overlaps a blocking task that pulls it.</summary>
        public sealed record Pull(TaskItem Blocked, TaskItem Blocking, int WorkingDays, bool IsLinked)
        {
            public int OverlapDays { get; init; }
        }
    }
}
