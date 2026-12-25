using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Shifting;

namespace Hasana.Infrastructure.Selections;

internal sealed class SelectedDates(ISelectionReader reader, IDateShifts shifts, IDueDateMoves moves, IDueDateReasons reasons) : ISelectedDates
{
    public async Task<SelectionDatesResult> ChangeAsync(SelectionDatesForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long[] ids = SelectedTasks.IdsOf(form.TaskIds);
        SelectionDatesResult result = new(0);
        await shifts.ChangeWithDependentsAsync(new ShiftRoots(ids, () => MayPushLaterAsync(ids, form, cancellationToken)), async downstream =>
        {
            SelectedTasks tasks = await reader.ReadAsync(ids, cancellationToken);
            SelectedRights rights = await reader.ReadRightsAsync(tasks, cancellationToken);
            SelectedTasks.RefuseWhenBlocked(tasks.BlockingBy(task => IsAt(task, form) ? null : rights.RefusalOf(task, SelectionAction.ChangeDates) ?? FaultOf(task, form)));
            string? reason = await reasons.WriteAsync(form.ReasonPreset, form.ReasonText, cancellationToken);
            HashSet<long> left = tasks.Readable.Values.Where(task => IsAt(task, form)).Select(task => task.Id).ToHashSet();
            IReadOnlyList<TaskItem> moving = await reader.FindAllReadableAsync(ids.Where(id => !left.Contains(id)).ToList(), cancellationToken);
            DueDateMoveGroup group = new(moving.Select(task => MoveOf(task, form) with { Reason = reason }).ToList(), shifts.IssueTicket(form.IsNoticeHeld))
            {
                Downstream = downstream,
                Fixed = left,
            };
            result = ResultOf(group, await moves.MoveTogetherAsync(group, cancellationToken));
        }, cancellationToken);
        return result;
    }

    private static DueDateMove MoveOf(TaskItem task, SelectionDatesForm form) => new(task, DueDateMoveKind.ByHand) { Due = form.Due, Start = form.Start };

    private static bool IsAt(TaskItem task, SelectionDatesForm form) => (form.Due is null || form.Due.Date == task.DueDate) && (form.Start is null || form.Start.Date == task.StartDate);

    /// <summary>Why <paramref name="task" /> cannot hold the Start date asked for beside the Due date it then has; null when it can.</summary>
    private static Refusal? FaultOf(TaskItem task, SelectionDatesForm form) =>
        form.Start is { Date: { } start } ? task.CheckStartDate(start, form.Due is { } due ? due.Date : task.DueDate).ToRefusal() : null;

    private static SelectionDatesResult ResultOf(DueDateMoveGroup group, MovedTogether moved)
    {
        int count = moved.Changes.Count(change => change.Due.IsMoved || change.Start.IsMoved);
        return count == 0
            ? new SelectionDatesResult(0)
            : new SelectionDatesResult(count)
            {
                UndoToken = group.Ticket?.Token,
                UndoExpiresAt = group.Ticket?.ExpiresAt,
                IsDueDateLater = moved.Changes.Any(change => change.IsPushedLater),
                Shifted = moved.Shifts.Shifted,
                Kept = moved.Shifts.Kept,
            };
    }

    private async Task<bool> MayPushLaterAsync(long[] ids, SelectionDatesForm form, CancellationToken cancellationToken) =>
        (await reader.ReadAsync(ids, cancellationToken)).Readable.Values.Any(task => SpanMove.Of(MoveOf(task, form)).IsLater);
}
