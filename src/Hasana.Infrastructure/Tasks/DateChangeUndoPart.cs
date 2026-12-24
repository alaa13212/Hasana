using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Dependencies;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class DateChangeUndoPart(
    HasanaDbContext db,
    ITaskAccess tasks,
    IWorkChanges changes,
    INoticeProducer notices,
    IMilestoneNews milestones,
    IDependencyEdits dependencies,
    IJobQueue jobs,
    TimeProvider clock) : ITaskUndoPart
{
    public TaskUndoOrder UndoOrder => TaskUndoOrder.Dates;

    public async Task<UndoPartInfo?> FindAsync(Guid token, CancellationToken cancellationToken)
    {
        List<DateChange> group = await db.DateChanges.AsNoTracking()
            .Where(item => item.Token == token)
            .OrderBy(item => item.TaskId)
            .ToListAsync(cancellationToken);
        if (group.Count == 0)
            return null;

        return new UndoPartInfo(group[0].ActorId, group[0].ExpiresAt, group.Select(item => item.TaskId).Union(group.Select(item => item.HeldBlockingTaskId).OfType<long>()).ToArray());
    }

    public async Task UndoAsync(Guid token, CancellationToken cancellationToken)
    {
        List<DateChange> group = await db.DateChanges
            .Where(item => item.Token == token)
            .OrderBy(item => item.TaskId)
            .ToListAsync(cancellationToken);
        if (group.Count == 0)
            return;

        foreach (DateChange change in group)
        {
            TaskItem task = await tasks.RequireReadAsync(change.TaskId, cancellationToken);
            await tasks.RequireMayChangeDatesAsync(task, cancellationToken);
            await RequireUnchangedSinceAsync(task, change, cancellationToken);

            task.UndoDateChange(change);
            if (change.Due.IsMoved && change.PauseId is { } pauseId && await db.DueDatePauses.SingleOrDefaultAsync(pause => pause.Id == pauseId, cancellationToken) is { } paused)
                paused.DueDateChangedAt = change.PauseDueDateChangedAtBefore;

            db.TaskActivities.RemoveRange(await db.TaskActivities.Where(entry => change.ActivityIds.Contains(entry.Id)).ToListAsync(cancellationToken));
            db.ProjectActivities.RemoveRange(await db.ProjectActivities.Where(entry => entry.Id == change.MilestoneActivityId).ToListAsync(cancellationToken));
            if (!change.IsNoticeHeld)
                await notices.ProduceDueDateChangeUndoneAsync(task, DueDateNotice.From(change), cancellationToken);

            if (change.HeldBlockingTaskId is null)
                db.DateChanges.Remove(change);
            else
                change.EndOffer(clock.GetUtcNow());
        }

        db.HeldConflicts.RemoveRange(await db.HeldConflicts.Where(held => held.Token == token).ToListAsync(cancellationToken));
        await changes.SaveSoFarAsync(cancellationToken);
        foreach (DateChange change in group.Where(item => item.HeldBlockingTaskId is not null))
        {
            await dependencies.TellHeldWaitingAsync(change, cancellationToken);
            if (change.HeldBlockingTaskId is null)
                db.DateChanges.Remove(change);
        }
    }

    public async Task SendHeldAsync(Guid token, CancellationToken cancellationToken)
    {
        List<DateChange> held = await db.DateChanges.Where(item => item.Token == token && item.IsNoticeHeld).ToListAsync(cancellationToken);
        foreach (DateChange change in held)
            await TellHeldAsync(change, cancellationToken);
    }

    public async Task ExpireAsync(Guid token, CancellationToken cancellationToken)
    {
        List<DateChange> group = await db.DateChanges.Where(item => item.Token == token).ToListAsync(cancellationToken);
        foreach (DateChange change in group)
        {
            if (change.IsNoticeHeld)
                await TellHeldAsync(change, cancellationToken);
            else
                await dependencies.TellHeldWaitingAsync(change, cancellationToken);

            if (await FindWaitingExpiryAsync(change, cancellationToken) is { } later)
                await jobs.EnqueueAtAsync(new TaskUndoExpiry(token), later, cancellationToken);
            else
                db.DateChanges.Remove(change);
        }
    }

    /// <summary>Sends every notice <paramref name="change" /> holds, keeping that of its new dependency while either of its tasks is closed.</summary>
    private async Task TellHeldAsync(DateChange change, CancellationToken cancellationToken)
    {
        await notices.ProduceHeldAsync(change, cancellationToken);
        await milestones.TellHeldAsync(change, cancellationToken);
        await dependencies.TellHeldWaitingAsync(change, cancellationToken);
    }

    /// <summary>When the last offer that can open a task of the dependency <paramref name="change" /> is still to tell of ends; null when none is open or nothing is left to tell.</summary>
    private async Task<DateTimeOffset?> FindWaitingExpiryAsync(DateChange change, CancellationToken cancellationToken) =>
        change.HeldBlockingTaskId is not { } blockingId
            ? null
            : await db.StatusChanges.Where(item => item.TaskId == blockingId || item.TaskId == change.TaskId).FindLastExpiryAsync(clock.GetUtcNow(), cancellationToken);

    /// <summary>Refuses when a date <paramref name="change" /> changed has changed since, or the dates it would put back no longer fit the task.</summary>
    private async Task RequireUnchangedSinceAsync(TaskItem task, DateChange change, CancellationToken cancellationToken)
    {
        bool hasNewValue = change.Due.IsMoved && task.DueDate != change.Due.To || change.Start.IsMoved && task.StartDate != change.Start.To;
        bool isDueDateChanged = change.Due.IsMoved;
        bool isStartDateChanged = change.Start.IsMoved;
        long last = change.ActivityIds.Max();
        bool hasLaterEntry = await db.TaskActivities.AnyAsync(entry => entry.TaskId == task.Id && entry.Id > last
                                                                       && (isDueDateChanged && (entry.Kind == ActivityKind.DueDateChanged || entry.Kind == ActivityKind.MilestoneDateChanged || entry.Kind == ActivityKind.DueDateShifted || entry.Kind == ActivityKind.DueDateShiftedByLink)
                                                                           || isStartDateChanged && entry.Kind == ActivityKind.StartDateChanged), cancellationToken);
        DateOnly? due = change.Due.IsMoved ? change.Due.From : task.DueDate;
        DateOnly? start = change.Start.IsMoved ? change.Start.From : task.StartDate;
        bool isStartMisplaced = start is { } begins && task.CheckStartDate(begins, due) != StartDateFault.None;
        if (hasNewValue || hasLaterEntry || isStartMisplaced)
            throw new RefusedException(Refusal.UndoDatesChangedSince);
    }
}
