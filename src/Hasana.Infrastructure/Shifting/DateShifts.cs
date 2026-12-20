using Hasana.Application.Calendar;
using Hasana.Application.Jobs;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Shifting;

internal sealed class DateShifts(HasanaDbContext db, IWorkChanges changes, ITeamRights rights, IVisibility visibility, IActivityLog activity, INoticeProducer notices, IJobQueue jobs, IWorkingCalendarService calendars, ICurrentSession session, TimeProvider clock) : IDateShifts
{
    public DateChangeTicket IssueTicket(bool isNoticeHeld) => new(Guid.NewGuid(), session.RequirePersonId(), clock.GetUtcNow() + DateChangeTicket.UNDO_LIFETIME, isNoticeHeld);

    public Task ChangeWithDependentsAsync(long[] rootIds, Func<Task> decide, CancellationToken cancellationToken) =>
        changes.ChangeTogetherAsync(async () =>
        {
            long[] held = rootIds.Union(await DependentsOfAsync(rootIds, cancellationToken)).ToArray();
            await changes.ChangeTasksAsync(held, async () =>
            {
                if ((await DependentsOfAsync(rootIds, cancellationToken)).Except(held).Any())
                    throw new DbUpdateConcurrencyException($"Shifting found new dependents of TaskIds={string.Join(',', rootIds)} while holding them");

                await decide();
            }, cancellationToken);
        }, cancellationToken);

    public async Task<ShiftList> ShiftAsync(ShiftCause cause, CancellationToken cancellationToken)
    {
        await changes.SaveSoFarAsync(cancellationToken);
        long[] roots = cause.Moved.Keys.Concat(cause.Links.Select(link => link.BlockedTaskId)).Distinct().ToArray();
        long[] ids = roots.Union(cause.Links.Select(link => link.BlockingTaskId)).Union(await DependentsOfAsync(roots, cancellationToken)).ToArray();
        Dictionary<long, TaskItem> tasks = await db.Tasks.Include(task => task.Project).Where(task => ids.Contains(task.Id)).ToDictionaryAsync(task => task.Id, cancellationToken);
        ILookup<long, Dependency> blockingLinks = (await db.Dependencies.AsNoTracking()
            .Where(link => ids.Contains(link.BlockedTaskId) && ids.Contains(link.BlockingTaskId)).ToListAsync(cancellationToken)).ToLookup(link => link.BlockedTaskId);
        ShiftRun run = new(cause, tasks, blockingLinks)
        {
            Calendar = await calendars.ReadCalendarAsync(clock, cancellationToken),
            Paused = (await db.OpenDueDatePauses.Where(pause => ids.Contains(pause.TaskId)).Select(pause => pause.TaskId).ToListAsync(cancellationToken)).ToHashSet(),
            Readable = await ReadableAsync(ids, cancellationToken),
        };

        List<DateChange> made = [];
        foreach (TaskItem task in run.InOrder())
        {
            if (cause.Moved.ContainsKey(task.Id) || TaskSpan.Of(task) is not { } span)
                continue;

            if (run.PullOn(task, span) is not { } pull)
                continue;

            if (await KeptReasonAsync(task, run, cancellationToken) is { } reason)
            {
                run.Kept.Add(new KeptTask(task.Id, run.NameOf(task), reason));
                continue;
            }

            made.Add(await ShiftAsync(pull, run, cancellationToken));
        }

        await changes.SaveSoFarAsync(cancellationToken);
        foreach (DateChange change in made)
            await jobs.EnqueueAtAsync(new DateChangeExpiry(change.Id), change.ExpiresAt, cancellationToken);

        return new ShiftList(run.Shifted, run.Kept);
    }

    public async Task<DateChangeResult> ShiftLinksAsync(IReadOnlyList<Dependency> links, bool isNoticeHeld, CancellationToken cancellationToken)
    {
        DateChangeTicket ticket = IssueTicket(isNoticeHeld);
        ShiftList shifted = await ShiftAsync(new ShiftCause(ticket) { Links = links }, cancellationToken);
        DateChangeResult result = new() { Shifted = shifted.Shifted, Kept = shifted.Kept };
        return shifted.Shifted.Count == 0 ? result : result with { UndoToken = ticket.Token, UndoExpiresAt = ticket.ExpiresAt };
    }

    /// <summary>Moves the task <paramref name="pull" /> pulls, records it as a push and the Date change that undoes it, and tells those concerned unless the ticket holds notices.</summary>
    private async Task<DateChange> ShiftAsync(ShiftRun.Pull pull, ShiftRun run, CancellationToken cancellationToken)
    {
        TaskItem task = pull.Blocked;
        DateChange change = run.Cause.Ticket.ChangeOf(task.Id);
        change.OriginalDueDateBefore = task.OriginalDueDate;
        run.Moved[task.Id] = TaskSpan.Of(task);
        DueDateChange due = task.ShiftDates(pull.WorkingDays, run.Calendar);
        change.Due = new DateMove(due.From, due.To);
        change.Start = due.Start;
        change.IsShift = true;
        change.DidCountPush = true;
        change.ShouldTellRequester = due.ShouldTellRequester;
        change.DidPassRequested = due.DidPassRequested;
        List<TaskActivity> entries = [activity.Record(task, new ActivityChange(ActivityKind.DueDateShifted, due.From.ToIsoDate(), due.To.ToIsoDate(), pull.Blocking.Id, pull.Blocking.Name))];
        if (activity.RecordStartMoved(task, due.Start) is { } started)
            entries.Add(started);

        await changes.SaveSoFarAsync(cancellationToken);
        change.ActivityIds = entries.Select(entry => entry.Id).ToArray();
        db.DateChanges.Add(change);
        if (!change.IsNoticeHeld)
            await notices.ProduceDueDateChangeAsync(task, DueDateNotice.From(change), cancellationToken);

        run.Shifted.Add(new ShiftedTask(task.Id, run.NameOf(task), change.Due, change.Start));
        return change;
    }

    /// <summary>Why <paramref name="task" />, which a shift would move, keeps its dates; null when it moves.</summary>
    private async Task<ShiftKeptReason?> KeptReasonAsync(TaskItem task, ShiftRun run, CancellationToken cancellationToken)
    {
        long actorId = run.Cause.Ticket.ActorId;
        if (task.IsClosed)
            return ShiftKeptReason.Closed;

        if (run.Paused.Contains(task.Id))
            return ShiftKeptReason.Paused;

        if (task.Project.ShiftMode == ShiftMode.None)
            return ShiftKeptReason.ShiftModeNone;

        if (!run.Rights.TryGetValue(task.AssigningTeamId, out TeamRights? teamRights))
        {
            teamRights = await rights.GetAsync(actorId, task.AssigningTeamId, cancellationToken);
            run.Rights[task.AssigningTeamId] = teamRights;
        }

        return task.MayChangeDueDate(actorId, teamRights) ? null : ShiftKeptReason.NoRight;
    }

    private async Task<HashSet<long>> ReadableAsync(long[] ids, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return (await db.Tasks.Where(scope.Tasks).Where(task => ids.Contains(task.Id)).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    /// <summary>The ids of every task that waits on one of <paramref name="taskIds" />, directly or through others.</summary>
    private async Task<long[]> DependentsOfAsync(long[] taskIds, CancellationToken cancellationToken) =>
        (await db.Database.SqlQuery<long>($"""
            WITH RECURSIVE downstream(id) AS (
                SELECT blocked_task_id FROM dependencies WHERE blocking_task_id = ANY({taskIds})
                UNION
                SELECT link.blocked_task_id FROM dependencies link JOIN downstream ON link.blocking_task_id = downstream.id)
            SELECT id AS "Value" FROM downstream
            """).ToListAsync(cancellationToken)).ToArray();

    /// <summary>One shift as it runs: the tasks it reaches, what holds them, and what it has moved and kept so far.</summary>
    private sealed class ShiftRun(ShiftCause cause, Dictionary<long, TaskItem> tasks, ILookup<long, Dependency> blockingLinks)
    {
        public ShiftCause Cause { get; } = cause;

        public required WorkingCalendar Calendar { get; init; }

        /// <summary>The ids of the tasks in a Due date pause.</summary>
        public required HashSet<long> Paused { get; init; }

        /// <summary>The ids of the tasks the caller may read.</summary>
        public required HashSet<long> Readable { get; init; }

        /// <summary>The spans before the move of the tasks moved so far, by hand or by the shift.</summary>
        public Dictionary<long, TaskSpan?> Moved { get; } = new(cause.Moved);

        /// <summary>The caller's rights in each assigning team read so far.</summary>
        public Dictionary<long, TeamRights> Rights { get; } = new();

        public List<ShiftedTask> Shifted { get; } = [];

        public List<KeptTask> Kept { get; } = [];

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
            foreach (Dependency link in blockingLinks[task.Id])
            {
                TaskItem blocking = tasks[link.BlockingTaskId];
                bool isLinked = Cause.Links.Any(added => added.BlockingTaskId == link.BlockingTaskId && added.BlockedTaskId == link.BlockedTaskId);
                if (TaskSpan.Of(blocking) is not { } after || !Moved.TryGetValue(blocking.Id, out TaskSpan? before) && !isLinked)
                    continue;

                int days = new ShiftPull(link.Type, before, after, span).WorkingDays(task.Project.ShiftMode, Calendar);
                if (days > (strongest?.WorkingDays ?? 0))
                    strongest = new Pull(task, blocking, days);
            }

            return strongest;
        }

        /// <summary>The name of <paramref name="task" /> as the caller may see it; null for Private task.</summary>
        public string? NameOf(TaskItem task) => Readable.Contains(task.Id) ? task.Name : null;

        /// <summary>The blocking task that moves a blocked task furthest, and by how many Working days.</summary>
        public sealed record Pull(TaskItem Blocked, TaskItem Blocking, int WorkingDays);
    }
}
