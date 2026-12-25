using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Shifting;

internal sealed class DueDateMoves(HasanaDbContext db, IDateShifts shifts, IActivityLog activity, IDateChangeRecorder recorder, TimeProvider clock) : IDueDateMoves
{
    public async Task<DateChangeResult> MoveAsync(DueDateMove move, CancellationToken cancellationToken)
    {
        MovedTogether moved = await MoveTogetherAsync(new DueDateMoveGroup([move], move.Ticket) { Downstream = move.Downstream }, cancellationToken);
        DateChangeResult change = moved.Changes[0];
        return change.Due.IsMoved || change.Start.IsMoved
            ? change with { UndoToken = move.Ticket?.Token, UndoExpiresAt = move.Ticket?.ExpiresAt, Shifted = moved.Shifts.Shifted, Kept = moved.Shifts.Kept }
            : change;
    }

    public async Task<MovedTogether> MoveTogetherAsync(DueDateMoveGroup group, CancellationToken cancellationToken)
    {
        List<DateChangeResult> results = [];
        List<MadeDateChange> made = [];
        Dictionary<long, SpanMove> spans = [];
        long[] taskIds = group.Moves.Select(move => move.Task.Id).ToArray();
        Dictionary<long, DueDatePause> pauses = await db.OpenDueDatePauses.Where(pause => taskIds.Contains(pause.TaskId)).ToDictionaryAsync(pause => pause.TaskId, cancellationToken);
        foreach (DueDateMove move in group.Moves)
        {
            TaskSpan? before = TaskSpan.Of(move.Task);
            (DateChangeResult result, MadeDateChange? change) = Make(move with { Ticket = group.Ticket }, pauses.GetValueOrDefault(move.Task.Id));
            results.Add(result);
            if (change is null)
                continue;

            made.Add(change);
            spans[move.Task.Id] = new SpanMove(before, TaskSpan.Of(move.Task));
        }

        if (made.Count == 0)
            return new MovedTogether(results, ShiftList.EMPTY);

        await recorder.RecordAsync(made, cancellationToken);
        ShiftCause cause = new(group.Ticket ?? shifts.IssueTicket(isNoticeHeld: false), group.Downstream) { Moved = spans, Fixed = group.Fixed };
        return new MovedTogether(results, await shifts.ShiftAsync(cause, cancellationToken));
    }

    /// <summary>
    ///     Changes the task of <paramref name="move" />, writes its activity and notes a new Due date on <paramref name="pause" />, the open pause it is in, if any; answers what
    ///     moved, and the change to record, null when nothing did.
    /// </summary>
    private (DateChangeResult Result, MadeDateChange? Made) Make(DueDateMove move, DueDatePause? pause)
    {
        TaskItem task = move.Task;
        DateOnly? dueBefore = task.DueDate;
        DateOnly? startBefore = task.StartDate;
        Repeat? repeatBefore = task.Repeat;
        int pushesBefore = task.PushCount;
        DateChange? change = StartChange(move, pause);

        DueDateChange due = ChangeDueDate(move);
        if (move.Start is { } start && task.SetStartDate(start.Date).ToRefusal() is { } refusal)
            throw new RefusedException(refusal);

        DateChangeResult result = new()
        {
            Due = new DateMove(dueBefore, task.DueDate),
            Start = new DateMove(startBefore, task.StartDate),
            DidStopRepeat = due.DidStopRepeat,
            IsMilestone = task.IsMilestone,
        };
        if (!result.Due.IsMoved && !result.Start.IsMoved)
            return (result, null);

        List<TaskActivity> entries = RecordActivity(move, result);
        if (result.Due.IsMoved && pause is not null)
            pause.DueDateChangedAt = clock.GetUtcNow();

        if (change is not null)
        {
            change.Due = result.Due;
            change.Start = result.Start;
            change.DidCountPush = task.PushCount > pushesBefore;
            change.StoppedRepeat = due.DidStopRepeat ? repeatBefore : null;
            change.ShouldTellRequester = due.ShouldTellRequester;
            change.DidPassRequested = due.DidPassRequested;
        }

        return (result, new MadeDateChange(task, due, change, entries));
    }

    /// <summary>The Date change that <paramref name="move" /> makes under its ticket, holding what undoing it puts back beside the dates, on <paramref name="pause" /> too; null without a ticket.</summary>
    private static DateChange? StartChange(DueDateMove move, DueDatePause? pause)
    {
        if (move.Ticket is not { } ticket)
            return null;

        DateChange change = ticket.ChangeOf(move.Task.Id);
        change.OriginalDueDateBefore = move.Task.OriginalDueDate;
        change.PauseId = pause?.Id;
        change.PauseDueDateChangedAtBefore = pause?.DueDateChangedAt;
        return change;
    }

    private static DueDateChange ChangeDueDate(DueDateMove move)
    {
        if (move.Due is not { } due)
            return default;

        if (move.Kind == DueDateMoveKind.Accepting)
            return move.Task.AcceptDueDate(due.Date);

        return due.Date == move.Task.DueDate ? default : move.Task.ChangeDueDate(due.Date);
    }

    /// <summary>Writes the entries of what <paramref name="moved" /> says moved or stopped, in the task's activity.</summary>
    private List<TaskActivity> RecordActivity(DueDateMove move, DateChangeResult moved)
    {
        TaskItem task = move.Task;
        List<TaskActivity> entries = [];
        if (moved.Due.IsMoved)
            entries.Add(activity.Record(task, ActivityChange.DueDateMoved(task, moved.Due) with { Reason = task.IsMilestone ? null : move.Reason }));

        if (activity.RecordStartMoved(task, moved.Start) is { } started)
            entries.Add(started);

        if (moved.DidStopRepeat)
            entries.Add(activity.Record(task, new ActivityChange(ActivityKind.RepeatStopped)));

        return entries;
    }
}
