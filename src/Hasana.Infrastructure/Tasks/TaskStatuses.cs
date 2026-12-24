using Hasana.Application.Calendar;
using Hasana.Application.Jobs;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Shifting;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskStatuses(
    HasanaDbContext db,
    IWorkChanges changes,
    IActivityLog activity,
    IReviewFollowUp followUp,
    INoticeProducer notices,
    IWorkingCalendarService calendars,
    IDateShifts shifts,
    IJobQueue jobs,
    IChangeActor actor,
    TimeProvider clock) : ITaskStatuses
{
    public async Task<StatusChangeResult> SetByHandAsync(StatusByHand change, CancellationToken cancellationToken)
    {
        TaskItem task = change.Task;
        StatusChange? record = StartRecord(change);
        List<ReviewRound> open = (change.Reviews.Work?.Deliverables ?? []).Where(deliverable => !deliverable.IsOver).Select(deliverable => deliverable.CurrentRound).ToList();
        if (change.DeclineReason is { } reason)
            activity.Record(task, new ActivityChange(ActivityKind.Declined, To: reason));

        ReviewTransition transition = new ReviewedTask(task, change.Reviews).SetStatusByHand(change.Status, clock.GetUtcNow());
        if (record is { IsNoticeHeld: true })
            await HoldMilestoneLateAsync(task, record, cancellationToken);

        await followUp.ApplyAsync(new TracedTransition(task, transition, record), cancellationToken);
        if (change.DeclineReason is not null && record is not { IsNoticeHeld: true })
            await notices.ProduceToRequesterAsync(task, NoticeKind.Declined, cancellationToken);

        if (record is null)
            return StatusChangeResult.NONE;

        record.NoteAfter(task);
        record.EndedRoundIds = open.Where(round => round.EndedAt is not null).Select(round => round.Id).ToArray();
        record.WithdrawnRequestIds = transition.WithdrawnRequests.Select(request => request.Id).ToArray();
        await changes.SaveSoFarAsync(cancellationToken);
        record.ActivityIds = db.TaskActivities.Local.Where(entry => entry.TaskId == task.Id).Select(entry => entry.Id).ToArray();
        record.MilestoneActivityId = db.ProjectActivities.Local.FirstOrDefault(entry => entry.Kind == ProjectActivityKind.MilestoneReached && entry.MilestoneId == task.Id)?.Id;
        await jobs.EnqueueAtAsync(new TaskUndoExpiry(record.Token), record.ExpiresAt, cancellationToken);
        return new StatusChangeResult { UndoToken = record.Token, UndoExpiresAt = record.ExpiresAt, Status = task.Status };
    }

    /// <summary>The record of <paramref name="change" /> as the task stands before it, added to be saved with it; null when it offers no Undo.</summary>
    private StatusChange? StartRecord(StatusByHand change)
    {
        if (actor.Kind != ActorKind.Person || !change.CanUndo || shifts.IssueTicket(change.IsNoticeHeld) is not { } ticket)
            return null;

        StatusChange record = StatusChange.Before(change.Task);
        record.Token = ticket.Token;
        record.ActorId = ticket.ActorId;
        record.ExpiresAt = ticket.ExpiresAt;
        record.IsNoticeHeld = ticket.IsNoticeHeld;
        record.IsDecline = change.DeclineReason is not null;
        db.StatusChanges.Add(record);
        return record;
    }

    /// <summary>Holds on <paramref name="record" /> the news that the date of <paramref name="task" />, a Milestone just reopened, has passed.</summary>
    private async Task HoldMilestoneLateAsync(TaskItem task, StatusChange record, CancellationToken cancellationToken)
    {
        if (!task.IsMilestone || !task.HasMilestoneLateNewsOn((await calendars.ReadCalendarAsync(clock, cancellationToken)).Today))
            return;

        record.HeldMilestoneLateFor = task.DueDate;
        task.MilestoneLateToldFor = task.DueDate;
    }
}
