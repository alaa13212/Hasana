using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Dependencies;
using Hasana.Infrastructure.GitHub;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Intake;
using Hasana.Infrastructure.MyWork;
using Hasana.Infrastructure.Reviews;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class StatusChangeUndoPart(
    HasanaDbContext db,
    ITaskAccess tasks,
    ITaskReviews reviews,
    ITriageGate triage,
    IDependencyLinks dependencies,
    IMyTaskPlaces places,
    INoticeProducer notices,
    IJobQueue jobs,
    TimeProvider clock) : ITaskUndoPart
{
    public TaskUndoOrder UndoOrder => TaskUndoOrder.Status;

    public async Task<UndoPartInfo?> FindAsync(Guid token, CancellationToken cancellationToken)
    {
        StatusChange? change = await db.StatusChanges.AsNoTracking().SingleOrDefaultAsync(item => item.Token == token, cancellationToken);
        return change is null ? null : new UndoPartInfo(change.ActorId, change.ExpiresAt, [change.TaskId]);
    }

    public async Task UndoAsync(Guid token, CancellationToken cancellationToken)
    {
        if (await FindTrackedAsync(token, cancellationToken) is not { } change)
            return;

        TaskItem task = change.IsDecline
            ? await tasks.RequireReadAsync(change.TaskId, cancellationToken)
            : await tasks.FindForChangeAsync(change.TaskId, cancellationToken);
        TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
        if (!change.IsUntouchedOn(task) || await HasLaterStatusAsync(change, cancellationToken) || !new ReviewedTask(task, state).Undo(change))
            throw new RefusedException(Refusal.UndoChangedSince);

        if (change.IsDecline && !await triage.MayTriageAsync(task, cancellationToken))
            throw new RefusedException(Refusal.TriageNotAllowed);

        if (change.DidDropStartDate && change.StartDateBefore is { } start && task.CheckStartDate(start, task.DueDate) != StartDateFault.None)
            throw new RefusedException(Refusal.UndoChangedSince);

        if (await HasAnsweredSinceAsync(task, change, cancellationToken))
            task.QuestionAskedById = null;

        if (change.EndedPauseId is { } pauseId && await db.DueDatePauses.SingleOrDefaultAsync(pause => pause.Id == pauseId, cancellationToken) is { } ended)
            ended.ResumedAt = null;

        if (!task.IsClosed)
            await ReopenAroundAsync(task, state, cancellationToken);

        await places.PutBackAsync(change.MovedPlaces, cancellationToken);
        db.TaskActivities.RemoveRange(await db.TaskActivities.Where(entry => change.ActivityIds.Contains(entry.Id)).ToListAsync(cancellationToken));
        db.ProjectActivities.RemoveRange(await db.ProjectActivities.Where(entry => entry.Id == change.MilestoneActivityId).ToListAsync(cancellationToken));
        db.StatusChanges.Remove(change);
    }

    public async Task SendHeldAsync(Guid token, CancellationToken cancellationToken)
    {
        if (await FindTrackedAsync(token, cancellationToken) is { } change)
            await SendWhileStandingAsync(change, cancellationToken);
    }

    public async Task ExpireAsync(Guid token, CancellationToken cancellationToken)
    {
        if (await FindTrackedAsync(token, cancellationToken) is not { } change)
            return;

        await SendWhileStandingAsync(change, cancellationToken);
        if (change.IsNoticeHeld && await FindLaterExpiryAsync(change, cancellationToken) is { } later)
        {
            await jobs.EnqueueAtAsync(new TaskUndoExpiry(token), later, cancellationToken);
            return;
        }

        db.StatusChanges.Remove(change);
    }

    private Task<StatusChange?> FindTrackedAsync(Guid token, CancellationToken cancellationToken) =>
        db.StatusChanges.SingleOrDefaultAsync(item => item.Token == token, cancellationToken);

    /// <summary>Sends what <paramref name="change" /> holds; while its task has been opened or closed again since, tells nothing and keeps the notices held.</summary>
    private async Task SendWhileStandingAsync(StatusChange change, CancellationToken cancellationToken)
    {
        if (!change.IsNoticeHeld || await db.Tasks.Include(row => row.Project).SingleOrDefaultAsync(row => row.Id == change.TaskId, cancellationToken) is not { } task || !change.StandsOn(task))
            return;

        change.IsNoticeHeld = false;
        if (change.IsDecline)
            await notices.ProduceToRequesterAsync(task, NoticeKind.Declined, cancellationToken);

        await dependencies.TellReleasedAsync(change, cancellationToken);
        if (task.IsMilestone && change.HeldMilestoneLateFor is { } late && late == task.DueDate)
            await notices.ProduceMilestoneLateAsync(task, change.ActorId, cancellationToken);
    }

    /// <summary>When the last offer to undo a later status change of the same task ends; null when none is open.</summary>
    private Task<DateTimeOffset?> FindLaterExpiryAsync(StatusChange change, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        return db.StatusChanges.Where(item => item.TaskId == change.TaskId && item.Id > change.Id && item.ExpiresAt > now)
            .MaxAsync(item => (DateTimeOffset?)item.ExpiresAt, cancellationToken);
    }

    /// <summary>Makes the open tasks that wait on <paramref name="task" />, open again, wait on it, and reads its pull requests again.</summary>
    private async Task ReopenAroundAsync(TaskItem task, TaskReviewState state, CancellationToken cancellationToken)
    {
        await dependencies.HoldAgainAsync(task, null, cancellationToken);
        if (state.Work?.HasPullRequest ?? false)
            await jobs.EnqueueAsync(new PullRequestRefresh(task.Id), cancellationToken);
    }

    /// <summary>Whether the status moved since <paramref name="change" />, even if it came back.</summary>
    private Task<bool> HasLaterStatusAsync(StatusChange change, CancellationToken cancellationToken)
    {
        long last = change.ActivityIds.Max();
        return db.TaskActivities.AnyAsync(entry => entry.TaskId == change.TaskId && entry.Id > last && entry.Kind == ActivityKind.StatusChanged, cancellationToken);
    }

    /// <summary>Whether the Requester of <paramref name="task" /> commented after <paramref name="change" /> closed it, which answers the question it put back.</summary>
    private async Task<bool> HasAnsweredSinceAsync(TaskItem task, StatusChange change, CancellationToken cancellationToken) =>
        change.QuestionAskedByIdBefore is not null
        && await db.Comments.AnyAsync(comment => comment.TaskId == task.Id && comment.AuthorId == task.RequesterId && comment.CreatedAt > change.ClosedAtAfter, cancellationToken);
}
