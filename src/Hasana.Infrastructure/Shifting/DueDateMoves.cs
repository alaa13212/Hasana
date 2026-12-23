using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Reviews;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Shifting;

internal sealed class DueDateMoves(HasanaDbContext db, IDateShifts shifts, IActivityLog activity, IReviewFollowUp followUp, IDateChangeRecorder recorder) : IDueDateMoves
{
    public async Task<DateChangeResult> MoveAsync(DueDateMove move, CancellationToken cancellationToken)
    {
        TaskItem task = move.Task;
        TaskSpan? spanBefore = TaskSpan.Of(task);
        DateOnly? dueBefore = task.DueDate;
        DateOnly? startBefore = task.StartDate;
        Repeat? repeatBefore = task.Repeat;
        int pushesBefore = task.PushCount;
        DateChange? change = move.Ticket is { } ticket ? await StartChangeAsync(task, ticket, cancellationToken) : null;

        DueDateChange due = ChangeDueDate(move);
        if (move.Start is { } start)
            Require(task.SetStartDate(start.Date));

        DateChangeResult result = new()
        {
            Due = new DateMove(dueBefore, task.DueDate),
            Start = new DateMove(startBefore, task.StartDate),
            DidStopRepeat = due.DidStopRepeat,
            IsMilestone = task.IsMilestone,
        };
        if (!result.Due.IsMoved && !result.Start.IsMoved)
            return result;

        List<TaskActivity> entries = RecordActivity(move, result);
        if (result.Due.IsMoved)
            await followUp.NoteDueDateChangedAsync(task, cancellationToken);

        if (change is null)
            await recorder.RecordWithoutUndoAsync(task, due, cancellationToken);
        else
        {
            change.Due = result.Due;
            change.Start = result.Start;
            change.DidCountPush = task.PushCount > pushesBefore;
            change.StoppedRepeat = due.DidStopRepeat ? repeatBefore : null;
            change.ShouldTellRequester = due.ShouldTellRequester;
            change.DidPassRequested = due.DidPassRequested;
            await recorder.RecordAsync([new MadeDateChange(task, change, entries)], cancellationToken);
        }

        ShiftList shifted = await ShiftAsync(move, new SpanMove(spanBefore, TaskSpan.Of(task)), cancellationToken);
        return result with { UndoToken = change?.Token, UndoExpiresAt = change?.ExpiresAt, Shifted = shifted.Shifted, Kept = shifted.Kept };
    }

    /// <summary>The Date change of <paramref name="task" /> under <paramref name="ticket" />, holding what undoing it puts back beside the dates.</summary>
    private async Task<DateChange> StartChangeAsync(TaskItem task, DateChangeTicket ticket, CancellationToken cancellationToken)
    {
        DueDatePause? pause = await db.OpenDueDatePauses.SingleOrDefaultAsync(item => item.TaskId == task.Id, cancellationToken);
        DateChange change = ticket.ChangeOf(task.Id);
        change.OriginalDueDateBefore = task.OriginalDueDate;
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

    private async Task<ShiftList> ShiftAsync(DueDateMove move, SpanMove span, CancellationToken cancellationToken)
    {
        if (move.Kind != DueDateMoveKind.ByHand && !span.IsLater)
            return ShiftList.EMPTY;

        ShiftCause cause = new(move.Ticket ?? shifts.IssueTicket(isNoticeHeld: false), move.Downstream) { Moved = new Dictionary<long, SpanMove> { [move.Task.Id] = span } };
        return await shifts.ShiftAsync(cause, cancellationToken);
    }

    private static void Require(StartDateFault fault)
    {
        Refusal? refusal = fault switch
        {
            StartDateFault.InIntake => Refusal.StartDateNotInIntake,
            StartDateFault.NoDueDate => Refusal.StartDateNeedsDueDate,
            StartDateFault.AfterDueDate => Refusal.StartDateAfterDueDate,
            StartDateFault.Milestone => Refusal.StartDateNotOnMilestone,
            _ => null,
        };
        if (refusal is { } reason)
            throw new RefusedException(reason);
    }
}
