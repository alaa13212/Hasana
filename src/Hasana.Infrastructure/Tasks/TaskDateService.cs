using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Reviews;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskDateService(HasanaDbContext db, IWorkChanges changes, ITeamRights rights, IActivityLog activity, IReviewFollowUp followUp, INoticeProducer notices, IJobQueue jobs, ICurrentSession session, TimeProvider clock) : ITaskDateService
{
    private static readonly TimeSpan UNDO_LIFETIME = TimeSpan.FromMinutes(5);

    public async Task<DateChangeResult> ChangeDatesAsync(ChangeDatesForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        DateChangeResult result = new();
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            await RequireMayChangeDatesAsync(task, cancellationToken);

            string? reason = await FormatReasonAsync(form.ReasonPreset, form.ReasonText, cancellationToken);
            DueDatePause? pause = await db.OpenDueDatePauses.SingleOrDefaultAsync(item => item.TaskId == task.Id, cancellationToken);
            DateChange change = new()
            {
                Token = Guid.NewGuid(),
                TaskId = task.Id,
                ActorId = session.RequirePersonId(),
                ExpiresAt = clock.GetUtcNow() + UNDO_LIFETIME,
                DueDateBefore = task.DueDate,
                StartDateBefore = task.StartDate,
                OriginalDueDateBefore = task.OriginalDueDate,
                PauseId = pause?.Id,
                PauseDueDateChangedAtBefore = pause?.DueDateChangedAt,
                IsNoticeHeld = form.IsNoticeHeld,
            };
            Repeat? repeat = task.Repeat;
            int pushes = task.ManualPushCount;
            DueDateChange due = default;
            if (form.Due is { } wantedDue && wantedDue.Date != task.DueDate)
                due = task.ChangeDueDate(wantedDue.Date);

            if (form.Start is { } wantedStart)
                SetStartDate(task, wantedStart.Date);

            change.DueDateAfter = task.DueDate;
            change.StartDateAfter = task.StartDate;
            change.IsDueDateMoved = change.DueDateAfter != change.DueDateBefore;
            change.IsStartDateMoved = change.StartDateAfter != change.StartDateBefore;
            result = new DateChangeResult
            {
                PreviousDueDate = change.DueDateBefore,
                DueDate = change.DueDateAfter,
                PreviousStartDate = change.StartDateBefore,
                StartDate = change.StartDateAfter,
                DidStopRepeat = due.DidStopRepeat,
            };
            if (!change.IsDueDateMoved && !change.IsStartDateMoved)
                return;

            change.DidCountPush = task.ManualPushCount > pushes;
            change.StoppedRepeat = due.DidStopRepeat ? repeat : null;
            change.ShouldTellRequester = due.ShouldTellRequester;
            change.DidPassRequested = due.DidPassRequested;
            List<TaskActivity> entries = new();
            if (change.IsDueDateMoved)
            {
                entries.Add(activity.Record(task, new ActivityChange(ActivityKind.DueDateChanged, change.DueDateBefore.ToIsoDate(), change.DueDateAfter.ToIsoDate(), Reason: reason)));
                await followUp.NoteDueDateChangedAsync(task, cancellationToken);
            }

            if (change.IsStartDateMoved)
                entries.Add(activity.Record(task, ActivityChange.StartDateMoved(new DateMove(change.StartDateBefore, change.StartDateAfter))));

            if (due.DidStopRepeat)
                entries.Add(activity.Record(task, new ActivityChange(ActivityKind.RepeatStopped)));

            await changes.SaveSoFarAsync(cancellationToken);
            change.ActivityIds = entries.Select(entry => entry.Id).ToArray();
            db.DateChanges.Add(change);
            if (!change.IsNoticeHeld)
                await notices.ProduceDueDateChangeAsync(task, change.ToNotice(), cancellationToken);

            await changes.SaveSoFarAsync(cancellationToken);
            await jobs.EnqueueAtAsync(new DateChangeExpiry(change.Id), change.ExpiresAt, cancellationToken);
            result = result with { UndoToken = change.Token, UndoExpiresAt = change.ExpiresAt };
        }, cancellationToken);
        return result;
    }

    public async Task UndoDateChangeAsync(Guid undoToken, CancellationToken cancellationToken)
    {
        long taskId = (await RequireOwnAsync(undoToken, cancellationToken)).TaskId;
        await changes.ChangeTaskAsReaderAsync(taskId, async task =>
        {
            DateChange change = await RequireOwnAsync(undoToken, cancellationToken);
            await RequireMayChangeDatesAsync(task, cancellationToken);
            await RequireUnchangedSinceAsync(task, change, cancellationToken);

            if (change.IsDueDateMoved)
            {
                task.DueDate = change.DueDateBefore;
                task.OriginalDueDate = change.OriginalDueDateBefore;
                if (change.DidCountPush)
                    task.ManualPushCount--;

                if (change.StoppedRepeat is { } repeat)
                    task.Repeat = repeat;

                if (await db.DueDatePauses.SingleOrDefaultAsync(pause => pause.Id == change.PauseId, cancellationToken) is { } paused)
                    paused.DueDateChangedAt = change.PauseDueDateChangedAtBefore;
            }

            if (change.IsStartDateMoved)
                task.StartDate = change.StartDateBefore;

            db.TaskActivities.RemoveRange(await db.TaskActivities.Where(entry => change.ActivityIds.Contains(entry.Id)).ToListAsync(cancellationToken));
            if (!change.IsNoticeHeld)
                await notices.ProduceDueDateUndoneAsync(task, change.ToNotice(), cancellationToken);

            db.DateChanges.Remove(change);
        }, cancellationToken);
    }

    public async Task CloseDateChangeAsync(Guid undoToken, CancellationToken cancellationToken)
    {
        long me = session.RequirePersonId();
        long? taskId = await db.DateChanges.Where(change => change.Token == undoToken && change.ActorId == me).Select(change => (long?)change.TaskId).SingleOrDefaultAsync(cancellationToken);
        if (taskId is not { } id)
            return;

        await changes.ChangeTaskAsReaderAsync(id, async task =>
        {
            if (await db.DateChanges.SingleOrDefaultAsync(item => item.Token == undoToken, cancellationToken) is not { IsNoticeHeld: true } change)
                return;

            change.IsNoticeHeld = false;
            await notices.ProduceDueDateChangeAsync(task, change.ToNotice(), cancellationToken);
        }, cancellationToken);
    }

    public async Task GiveDateChangeReasonAsync(DateChangeReasonForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long taskId = (await RequireOwnAsync(form.UndoToken, cancellationToken)).TaskId;
        await changes.ChangeTaskAsReaderAsync(taskId, async task =>
        {
            DateChange change = await RequireOwnAsync(form.UndoToken, cancellationToken);
            await RequireMayChangeDatesAsync(task, cancellationToken);
            string? reason = await FormatReasonAsync(form.ReasonPreset, form.ReasonText, cancellationToken);
            TaskActivity? entry = await db.TaskActivities.SingleOrDefaultAsync(item => change.ActivityIds.Contains(item.Id) && item.Kind == ActivityKind.DueDateChanged, cancellationToken);
            if (entry is not null)
                entry.Reason = reason;
        }, cancellationToken);
    }

    /// <summary>The caller's move named by <paramref name="undoToken" />, while it can still be undone.</summary>
    private async Task<DateChange> RequireOwnAsync(Guid undoToken, CancellationToken cancellationToken)
    {
        long me = session.RequirePersonId();
        DateTimeOffset now = clock.GetUtcNow();
        return await db.DateChanges.AsNoTracking().SingleOrDefaultAsync(change => change.Token == undoToken && change.ActorId == me && change.ExpiresAt > now, cancellationToken)
               ?? throw new RefusedException(Refusal.DateUndoExpired);
    }

    /// <summary>Refuses when a date <paramref name="change" /> moved has changed since, or the dates it would put back no longer fit the task.</summary>
    private async Task RequireUnchangedSinceAsync(TaskItem task, DateChange change, CancellationToken cancellationToken)
    {
        bool hasNewValue = change.IsDueDateMoved && task.DueDate != change.DueDateAfter || change.IsStartDateMoved && task.StartDate != change.StartDateAfter;
        long last = change.ActivityIds.Max();
        bool hasLaterEntry = await db.TaskActivities.AnyAsync(entry => entry.TaskId == task.Id && entry.Id > last
                                                                       && (change.IsDueDateMoved && entry.Kind == ActivityKind.DueDateChanged
                                                                           || change.IsStartDateMoved && entry.Kind == ActivityKind.StartDateChanged), cancellationToken);
        DateOnly? due = change.IsDueDateMoved ? change.DueDateBefore : task.DueDate;
        DateOnly? start = change.IsStartDateMoved ? change.StartDateBefore : task.StartDate;
        bool isStartMisplaced = start is { } begins && (task.IsInIntake || due is not { } ends || begins > ends);
        if (hasNewValue || hasLaterEntry || isStartMisplaced)
            throw new RefusedException(Refusal.UndoDatesChangedSince);
    }

    private static void SetStartDate(TaskItem task, DateOnly? start)
    {
        if (start is { } date && date != task.StartDate)
        {
            if (task.IsInIntake)
                throw new RefusedException(Refusal.StartDateNotInIntake);

            if (!task.CanHaveStartDate)
                throw new RefusedException(Refusal.StartDateNeedsDueDate);

            if (task.IsStartAfterDue(date))
                throw new RefusedException(Refusal.StartDateAfterDueDate);
        }

        task.StartDate = start;
    }

    private async Task RequireMayChangeDatesAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (task.IsClosed)
            throw new RefusedException(Refusal.ClosedTaskDatesNotChanged);

        TeamRights teamRights = await rights.GetAsync(session.RequirePersonId(), task.AssigningTeamId, cancellationToken);
        if (!task.MayChangeDueDate(session.RequirePersonId(), teamRights))
            throw new RefusedException(Refusal.DueDateNotAllowed);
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
