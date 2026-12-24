using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Comments;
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
    IQuestionAnswers answers,
    IJobQueue jobs,
    TimeProvider clock) : ITaskUndoPart
{
    private static readonly string[] CLOSED_STATUSES = Enum.GetValues<WorkStatus>().Where(status => status.IsClosed()).Select(status => status.ToString()).ToArray();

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
        if (!change.IsUntouchedOn(task) || await HasLaterStatusAsync(change, cancellationToken) || !new ReviewedTask(task, state).Undo(change, clock.GetUtcNow()))
            throw new RefusedException(Refusal.UndoChangedSince);

        if (change.IsDecline && !await triage.MayTriageAsync(task, cancellationToken))
            throw new RefusedException(Refusal.TriageNotAllowed);

        if (change.DidDropStartDate && change.StartDateBefore is { } start && task.CheckStartDate(start, task.DueDate) != StartDateFault.None)
            throw new RefusedException(Refusal.UndoChangedSince);

        await EndQuestionAsync(task, change, cancellationToken);

        if (change.EndedPauseId is { } pauseId && await db.DueDatePauses.SingleOrDefaultAsync(pause => pause.Id == pauseId, cancellationToken) is { } ended)
            ended.ResumedAt = null;

        if (!task.IsClosed)
            await ReopenAroundAsync(task, state, cancellationToken);

        await places.PutBackAsync(change.MovedPlaces, cancellationToken);
        await places.GiveSectionsBackAsync(change, cancellationToken);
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
        if (!change.IsNoticeHeld || await HasOpenedOrClosedSinceAsync(change, cancellationToken))
            return;

        if (await db.Tasks.Include(row => row.Project).SingleOrDefaultAsync(row => row.Id == change.TaskId, cancellationToken) is not { } task)
            return;

        change.IsNoticeHeld = false;
        if (change.IsDecline)
            await notices.ProduceToRequesterAsync(task, NoticeKind.Declined, cancellationToken);

        await dependencies.TellReleasedAsync(change, cancellationToken);
        if (task.IsMilestone && change.HeldMilestoneLateFor is { } late && late == task.DueDate)
            await notices.ProduceMilestoneLateAsync(task, new Maker(ActorKind.Person, change.ActorId), cancellationToken);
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
    private Task<bool> HasLaterStatusAsync(StatusChange change, CancellationToken cancellationToken) =>
        EntriesAfter(change).AnyAsync(entry => entry.Kind == ActivityKind.StatusChanged, cancellationToken);

    /// <summary>Whether the task was opened or closed since <paramref name="change" />, even if it came back.</summary>
    private Task<bool> HasOpenedOrClosedSinceAsync(StatusChange change, CancellationToken cancellationToken) =>
        EntriesAfter(change).AnyAsync(entry => entry.Kind == ActivityKind.StatusChanged && CLOSED_STATUSES.Contains(entry.From!) != CLOSED_STATUSES.Contains(entry.To!), cancellationToken);

    /// <summary>The activity entries of the task recorded after those of <paramref name="change" />.</summary>
    private IQueryable<TaskActivity> EntriesAfter(StatusChange change)
    {
        long last = change.ActivityIds.Max();
        return db.TaskActivities.Where(entry => entry.TaskId == change.TaskId && entry.Id > last);
    }

    /// <summary>
    ///     Ends the question that undoing <paramref name="change" /> put back on <paramref name="task" /> when its Requester has answered it since, telling of
    ///     the answer, or was assigned the task.
    /// </summary>
    private async Task EndQuestionAsync(TaskItem task, StatusChange change, CancellationToken cancellationToken)
    {
        if (task.QuestionAskedById is null)
            return;

        DateTimeOffset? assignedAt = await EntriesAfter(change)
            .Where(entry => entry.Kind == ActivityKind.Assigned && entry.TargetId == task.RequesterId)
            .MinAsync(entry => (DateTimeOffset?)entry.At, cancellationToken);
        Comment? answer = await db.Comments.Include(comment => comment.Mentions)
            .Where(comment => comment.TaskId == task.Id && comment.AuthorId == task.RequesterId && comment.DeletedAt == null)
            .Where(comment => comment.CreatedAt > change.ClosedAtAfter && (assignedAt == null || comment.CreatedAt < assignedAt))
            .OrderBy(comment => comment.CreatedAt).ThenBy(comment => comment.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (answer is not null)
            await answers.TakeAsync(task, answer, cancellationToken);
        else if (assignedAt is not null)
            task.QuestionAskedById = null;
    }
}
