using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Shifting;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskDateService(HasanaDbContext db, IWorkChanges changes, IDateShifts shifts, ITaskAccess tasks, IActivityLog activity, IReviewFollowUp followUp, IDateChangeRecorder recorder, ITaskUndoService undo, ITaskUndoCoordinator coordinator, ICurrentSession session, TimeProvider clock) : ITaskDateService
{
    public async Task<DateChangeResult> ChangeDatesAsync(ChangeDatesForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        DateChangeResult result = new();
        await shifts.ChangeWithDependentsAsync(new ShiftRoots([form.TaskId], () => MayPushLaterAsync(form, cancellationToken)), async downstream =>
        {
            TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
            await tasks.RequireMayChangeDatesAsync(task, cancellationToken);

            string? reason = await FormatReasonAsync(form.ReasonPreset, form.ReasonText, cancellationToken);
            DueDatePause? pause = await db.OpenDueDatePauses.SingleOrDefaultAsync(item => item.TaskId == task.Id, cancellationToken);
            DateChangeTicket ticket = shifts.IssueTicket(form.IsNoticeHeld);
            DateChange change = ticket.ChangeOf(task.Id);
            change.OriginalDueDateBefore = task.OriginalDueDate;
            change.PauseId = pause?.Id;
            change.PauseDueDateChangedAtBefore = pause?.DueDateChangedAt;
            TaskSpan? spanBefore = TaskSpan.Of(task);
            DateOnly? dueBefore = task.DueDate;
            DateOnly? startBefore = task.StartDate;
            Repeat? repeat = task.Repeat;
            int pushes = task.PushCount;
            DueDateChange due = default;
            if (form.Due is { } wantedDue && wantedDue.Date != task.DueDate)
                due = task.ChangeDueDate(wantedDue.Date);

            if (form.Start is { } wantedStart)
                Require(task.SetStartDate(wantedStart.Date));

            change.Due = new DateMove(dueBefore, task.DueDate);
            change.Start = new DateMove(startBefore, task.StartDate);
            result = new DateChangeResult { Due = change.Due, Start = change.Start, DidStopRepeat = due.DidStopRepeat, IsMilestone = task.IsMilestone };
            if (!change.Due.IsMoved && !change.Start.IsMoved)
                return;

            change.DidCountPush = task.PushCount > pushes;
            change.StoppedRepeat = due.DidStopRepeat ? repeat : null;
            change.ShouldTellRequester = due.ShouldTellRequester;
            change.DidPassRequested = due.DidPassRequested;
            List<TaskActivity> entries = new();
            if (change.Due.IsMoved)
            {
                entries.Add(activity.Record(task, ActivityChange.DueDateMoved(task, change.Due) with { Reason = task.IsMilestone ? null : reason }));
                await followUp.NoteDueDateChangedAsync(task, cancellationToken);
            }

            if (activity.RecordStartMoved(task, change.Start) is { } started)
                entries.Add(started);

            if (activity.RecordRepeatStopped(task, due) is { } stopped)
                entries.Add(stopped);

            await recorder.RecordAsync([new MadeDateChange(task, change, entries)], cancellationToken);
            ShiftCause cause = new(ticket, downstream) { Moved = new Dictionary<long, SpanMove> { [task.Id] = new(spanBefore, TaskSpan.Of(task)) } };
            ShiftList shifted = await shifts.ShiftAsync(cause, cancellationToken);
            result = result with { UndoToken = change.Token, UndoExpiresAt = change.ExpiresAt, Shifted = shifted.Shifted, Kept = shifted.Kept };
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
