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
        SelectionDatesResult result = SelectionDatesResult.NONE;
        await shifts.ChangeWithDependentsAsync(new ShiftRoots(ids, () => FindRootsAsync(ids, form, cancellationToken)), async downstream =>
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
            MovedTogether moved = await moves.MoveTogetherAsync(group, cancellationToken);
            result = SelectionDatesResult.From(moved.Changes, moved.Shifts.ToReadout(group.Ticket));
        }, cancellationToken);
        return result;
    }

    private static DueDateMove MoveOf(TaskItem task, SelectionDatesForm form) => new(task, DueDateMoveKind.ByHand) { Due = form.Due, Start = form.Start };

    private static bool IsAt(TaskItem task, SelectionDatesForm form) => (form.Due is null || form.Due.Date == task.DueDate) && (form.Start is null || form.Start.Date == task.StartDate);

    /// <summary>Why <paramref name="task" /> cannot hold the Start date asked for beside the Due date it then has; null when it can.</summary>
    private static Refusal? FaultOf(TaskItem task, SelectionDatesForm form) =>
        form.Start is { Date: { } start } ? task.CheckStartDate(start, form.Due is { } due ? due.Date : task.DueDate).ToRefusal() : null;

    /// <summary>All of <paramref name="ids" /> when the caller may read every one and <paramref name="form" /> may move one of them later; none otherwise.</summary>
    private async Task<long[]> FindRootsAsync(long[] ids, SelectionDatesForm form, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<long, TaskItem> readable = (await reader.ReadAsync(ids, cancellationToken)).Readable;
        return ids.All(readable.ContainsKey) && readable.Values.Any(task => SpanMove.Of(MoveOf(task, form)).IsLater) ? ids : [];
    }
}
