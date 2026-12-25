using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Shifting;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskDateService(HasanaDbContext db, IWorkChanges changes, IDateShifts shifts, ITaskAccess tasks, IDueDateMoves moves, IDueDateReasons reasons, ITaskUndoService undo, ITaskUndoCoordinator coordinator, ICurrentSession session, TimeProvider clock) : ITaskDateService
{
    public async Task<DateChangeResult> ChangeDatesAsync(ChangeDatesForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        DateChangeResult result = new();
        await shifts.ChangeWithDependentsAsync(new ShiftRoots([form.TaskId], () => MayPushLaterAsync(form, cancellationToken)), async downstream =>
        {
            TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
            await tasks.RequireMayChangeDatesAsync(task, cancellationToken);
            if (form.Seen is { } seen && (seen.Start, seen.Due) != (task.StartDate, task.DueDate))
                throw new RefusedException(Refusal.DatesChanged);

            string? reason = await reasons.WriteAsync(form.ReasonPreset, form.ReasonText, cancellationToken);
            result = await moves.MoveAsync(new DueDateMove(task, DueDateMoveKind.ByHand)
            {
                Due = form.Due,
                Start = form.Start,
                Reason = reason,
                Ticket = shifts.IssueTicket(form.IsNoticeHeld),
                Downstream = downstream,
            }, cancellationToken);
        }, cancellationToken);
        return result;
    }

    public Task UndoDateChangeAsync(Guid undoToken, CancellationToken cancellationToken) =>
        coordinator.UndoDateChangeAsync(undoToken, cancellationToken);

    public Task CloseDateChangeAsync(Guid undoToken, CancellationToken cancellationToken) =>
        undo.CloseAsync(undoToken, cancellationToken);

    public async Task GiveDateChangeReasonAsync(DateChangeReasonForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long[] movedIds = MovedByHand(await RequireOwnAsync(form.UndoToken, cancellationToken));
        if (movedIds.Length == 0)
            return;

        await changes.ChangeTasksAsync(movedIds, async () =>
        {
            IReadOnlyList<DateChange> group = await RequireOwnAsync(form.UndoToken, cancellationToken);
            foreach (long taskId in MovedByHand(group))
                await tasks.RequireMayChangeDatesAsync(await tasks.RequireReadAsync(taskId, cancellationToken), cancellationToken);

            string? reason = await reasons.WriteAsync(form.ReasonPreset, form.ReasonText, cancellationToken);
            long[] entryIds = group.Where(change => !change.IsShift).SelectMany(change => change.ActivityIds).ToArray();
            foreach (TaskActivity entry in await db.TaskActivities.Where(item => entryIds.Contains(item.Id) && item.Kind == ActivityKind.DueDateChanged).ToListAsync(cancellationToken))
                entry.Reason = reason;
        }, cancellationToken);
    }

    /// <summary>The ids of the tasks <paramref name="group" /> moved by hand, without its shifts.</summary>
    private static long[] MovedByHand(IReadOnlyList<DateChange> group) => group.Where(change => !change.IsShift).Select(change => change.TaskId).ToArray();

    /// <summary>Whether <paramref name="form" /> would give the task a span, or move its Start date or Due date later, as only such a move shifts dependents.</summary>
    private async Task<bool> MayPushLaterAsync(ChangeDatesForm form, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
        return SpanMove.Of(new DueDateMove(task, DueDateMoveKind.ByHand) { Due = form.Due, Start = form.Start }).IsLater;
    }

    /// <summary>The caller's Date change named by <paramref name="undoToken" />, the move and its shifts, while it can still be undone.</summary>
    private async Task<IReadOnlyList<DateChange>> RequireOwnAsync(Guid undoToken, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        List<DateChange> group = await db.DateChanges.AsNoTracking().Where(item => item.Token == undoToken && item.ExpiresAt > now).OrderBy(item => item.TaskId).ToListAsync(cancellationToken);
        if (group.Count == 0)
            throw new RefusedException(Refusal.DateUndoExpired);

        return group[0].ActorId == session.RequirePersonId() ? group : throw new RefusedException(Refusal.DateUndoNotYours);
    }
}
