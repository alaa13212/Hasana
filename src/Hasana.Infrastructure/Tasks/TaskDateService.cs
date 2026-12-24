using Hasana.Application.Refusals;
using Hasana.Application.Settings;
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

internal sealed class TaskDateService(HasanaDbContext db, IWorkChanges changes, IDateShifts shifts, ITaskAccess tasks, IDueDateMoves moves, ITaskUndoService undo, ITaskUndoCoordinator coordinator, ICurrentSession session, TimeProvider clock) : ITaskDateService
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

            string? reason = await FormatReasonAsync(form.ReasonPreset, form.ReasonText, cancellationToken);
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
        if ((await RequireOwnAsync(form.UndoToken, cancellationToken)).SingleOrDefault(change => !change.IsShift) is not { } moved)
            return;

        await changes.ChangeTaskAsReaderAsync(moved.TaskId, async task =>
        {
            DateChange change = (await RequireOwnAsync(form.UndoToken, cancellationToken)).Single(item => !item.IsShift);
            await tasks.RequireMayChangeDatesAsync(task, cancellationToken);
            string? reason = await FormatReasonAsync(form.ReasonPreset, form.ReasonText, cancellationToken);
            TaskActivity? entry = await db.TaskActivities.SingleOrDefaultAsync(item => change.ActivityIds.Contains(item.Id) && item.Kind == ActivityKind.DueDateChanged, cancellationToken);
            if (entry is not null)
                entry.Reason = reason;
        }, cancellationToken);
    }

    /// <summary>Whether <paramref name="form" /> would give the task a span, or move its Start date or Due date later, as only such a move shifts dependents.</summary>
    private async Task<bool> MayPushLaterAsync(ChangeDatesForm form, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
        TaskSpan? after = TaskSpan.Of(form.Start is { } start ? start.Date : task.StartDate, form.Due is { } due ? due.Date : task.DueDate);
        return new SpanMove(TaskSpan.Of(task), after).IsLater;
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

    private async Task<string?> FormatReasonAsync(string? reasonPreset, string reasonText, CancellationToken cancellationToken)
    {
        string? preset = string.IsNullOrWhiteSpace(reasonPreset) ? null : reasonPreset.Trim();
        string? text = string.IsNullOrWhiteSpace(reasonText) ? null : reasonText.Trim();
        if (preset is not null && !OrganisationSettings.OTHER_REASON_NAMES.Contains(preset, StringComparer.OrdinalIgnoreCase))
        {
            string[] presets = await db.Organisations.AsNoTracking().Select(organisation => organisation.DueDateReasonPresets).SingleAsync(cancellationToken);
            if (!presets.Contains(preset, StringComparer.Ordinal))
                throw new RefusedException(Refusal.UnknownDueDateReasonPreset);
        }

        if (preset is null)
            return text;

        if (text is null)
            return preset;

        string combined = $"{preset}: {text}";
        return combined.Length <= TaskActivity.MAX_VALUE_LENGTH ? combined : combined[..TaskActivity.MAX_VALUE_LENGTH];
    }
}
