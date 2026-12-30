using Hasana.Application.Jobs;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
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
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskStatuses(
    HasanaDbContext db,
    IWorkChanges changes,
    IActivityLog activity,
    IReviewFollowUp followUp,
    INoticeProducer notices,
    IDateShifts shifts,
    IVisibility visibility,
    IJobQueue jobs,
    IChangeActor actor,
    TimeProvider clock) : ITaskStatuses
{
    public async Task<StatusChangeResult> SetByHandAsync(StatusByHand change, CancellationToken cancellationToken)
    {
        TaskItem task = change.Task;
        WorkStatus before = task.Status;
        StatusChange? record = StartRecord(change);
        List<ReviewRound> open = (change.Reviews.Work?.Deliverables ?? []).Where(deliverable => !deliverable.IsOver).Select(deliverable => deliverable.CurrentRound).ToList();
        if (change.DeclineReason is { } reason)
            activity.Record(task, new ActivityChange(ActivityKind.Declined, To: reason));

        ReviewTransition transition = new ReviewedTask(task, change.Reviews).SetStatusByHand(change.Status, clock.GetUtcNow());
        long[] finalVerdictIds = FinaliseVerdicts(change.Reviews.Work, open);
        TaskItem? copy = await followUp.ApplyAsync(new TracedTransition(task, transition, record), cancellationToken);
        if (change.DeclineReason is not null && record is not { IsNoticeHeld: true })
            await notices.ProduceToRequesterAsync(task, NoticeKind.Declined, cancellationToken);

        if (change.IsMerge && record is not { IsNoticeHeld: true })
            await notices.ProduceToRequesterAsync(task, NoticeKind.MergedAsDuplicate, cancellationToken);

        if (actor.Kind != ActorKind.Person)
            return StatusChangeResult.NONE;

        StatusChangeReadout readout = new(before, task.Status)
        {
            Record = record,
            NextCopy = copy is null ? null : NextCopy.From(copy, change.IsInSelection ? null : await FindPathAsync(copy, cancellationToken)),
            OpenSubtaskCount = change.IsInSelection || task.Status != WorkStatus.Done ? 0 : await CountOpenSubtasksAsync([task.Id], cancellationToken),
        };
        if (record is null)
            return StatusChangeResult.From(readout);

        record.NoteAfter(task);
        record.EndedRoundIds = open.Where(round => round.EndedAt is not null).Select(round => round.Id).ToArray();
        record.FinalVerdictIds = finalVerdictIds;
        record.WithdrawnRequestIds = transition.WithdrawnRequests.Select(request => request.Id).ToArray();
        await changes.SaveSoFarAsync(cancellationToken);
        record.ActivityIds = db.TaskActivities.Local.Where(entry => entry.TaskId == task.Id).Select(entry => entry.Id).ToArray();
        record.MilestoneActivityId = db.ProjectActivities.Local.FirstOrDefault(entry => entry.Kind == ProjectActivityKind.MilestoneReached && entry.MilestoneId == task.Id)?.Id;
        await jobs.EnqueueAtAsync(new TaskUndoExpiry(record.Token), record.ExpiresAt, cancellationToken);
        return StatusChangeResult.From(readout);
    }

    public Task<int> CountOpenSubtasksAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken) =>
        db.Tasks.CountAsync(task => task.ClosedAt == null && task.Ancestors.Any(above => taskIds.Contains(above.AncestorId)), cancellationToken);

    /// <summary>
    ///     Leaves the verdicts of <paramref name="review" /> final once a person set the status, and answers their ids; one a Rule set only notes which of the
    ///     <paramref name="open" /> rounds it ended.
    /// </summary>
    private long[] FinaliseVerdicts(WorkReview? review, IReadOnlyList<ReviewRound> open)
    {
        if (actor.Kind.HasPerson())
            return review?.Finalise(VerdictFinality.StatusSet) ?? [];

        foreach (ReviewRound round in open.Where(round => round.EndedAt is not null))
            round.IsEndedByRule = true;

        return [];
    }

    /// <summary>The path of the page that shows <paramref name="task" /> to the person who makes the change; null when they may not read it.</summary>
    private async Task<string?> FindPathAsync(TaskItem task, CancellationToken cancellationToken)
    {
        await changes.SaveSoFarAsync(cancellationToken);
        IReadOnlyList<TaskPage> pages = await db.ReadTaskPagesAsync(await visibility.GetScopeAsync(cancellationToken), [task.Id], cancellationToken);
        return pages.Count == 0 ? null : ProjectLink.TaskPathOf(pages[0].PageProjectId ?? task.ProjectId, task.Id);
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
        record.IsMerge = change.IsMerge;
        db.StatusChanges.Add(record);
        return record;
    }
}
