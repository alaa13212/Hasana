using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Comments;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Dependencies;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.GitHub;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Intake;
using Hasana.Infrastructure.MyWork;
using Hasana.Infrastructure.Projects;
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
    IMilestoneNews milestones,
    IQuestionAnswers answers,
    IJobQueue jobs,
    IExpectedFollowUp expected,
    TimeProvider clock) : ITaskUndoPart
{

    public TaskUndoOrder UndoOrder => TaskUndoOrder.Status;

    public async Task<IReadOnlyList<UndoPartInfo>> FindAsync(Guid[] tokens, CancellationToken cancellationToken)
    {
        List<StatusChange> found = await db.StatusChanges.AsNoTracking().Where(item => tokens.Contains(item.Token)).ToListAsync(cancellationToken);
        return found.Select(UndoPartInfo.From).ToList();
    }

    public async Task UndoAsync(Guid token, CancellationToken cancellationToken)
    {
        if (await FindTrackedAsync(token, cancellationToken) is not { } change)
            return;

        TaskItem task = change.IsTriage
            ? await tasks.RequireReadAsync(change.TaskId, cancellationToken)
            : await tasks.FindForChangeAsync(change.TaskId, cancellationToken);
        TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
        if (!change.IsUntouchedOn(task) || await HasLaterStatusAsync(change, cancellationToken) || !new ReviewedTask(task, state).Undo(change, clock.GetUtcNow()))
            throw new RefusedException(Refusal.UndoChangedSince);

        if (change.IsTriage && !await triage.MayTriageAsync(task, cancellationToken))
            throw new RefusedException(Refusal.TriageNotAllowed);

        if (change.DidDropStartDate && change.StartDateBefore is { } start && task.CheckStartDate(start, task.DueDate) != StartDateFault.None)
            throw new RefusedException(Refusal.UndoChangedSince);

        if (!change.IsOpenThroughout)
            await EndQuestionAsync(task, change, cancellationToken);

        if (change.EndedPauseId is { } pauseId && await db.DueDatePauses.SingleOrDefaultAsync(pause => pause.Id == pauseId, cancellationToken) is { } ended)
            ended.ResumedAt = null;

        if (!task.IsClosed && !change.IsOpenThroughout)
            await ReopenAroundAsync(task, state, cancellationToken);

        await expected.FollowAsync(task, new ReviewTransition(task.Status, task.Status, [], [], state), cancellationToken);
        if (!task.IsClosed && state.IsStalled)
            await jobs.EnqueueAsync(new RecheckReviews { TaskIds = [task.Id] }, cancellationToken);

        await places.PutBackAsync(change.MovedPlaces, cancellationToken);
        await places.GiveSectionsBackAsync(change, cancellationToken);
        db.TaskActivities.RemoveRange(await db.TaskActivities.Where(entry => change.ActivityIds.Contains(entry.Id)).ToListAsync(cancellationToken));
        db.ProjectActivities.RemoveRange(await db.ProjectActivities.Where(entry => entry.Id == change.MilestoneActivityId).ToListAsync(cancellationToken));
        db.StatusChanges.Remove(change);
    }

    public async Task SendHeldAsync(Guid[] tokens, CancellationToken cancellationToken) =>
        await SendWhileStandingAsync(await db.StatusChanges.Where(item => tokens.Contains(item.Token)).OrderBy(item => item.Id).ToListAsync(cancellationToken), cancellationToken);

    public async Task ExpireAsync(Guid token, CancellationToken cancellationToken)
    {
        if (await FindTrackedAsync(token, cancellationToken) is not { } change)
            return;

        await SendWhileStandingAsync([change], cancellationToken);
        if (change.IsNoticeHeld && await FindLaterExpiryAsync(change, cancellationToken) is { } later)
        {
            await jobs.EnqueueAtAsync(new TaskUndoExpiry(token), later, cancellationToken);
            return;
        }

        db.StatusChanges.Remove(change);
    }

    private Task<StatusChange?> FindTrackedAsync(Guid token, CancellationToken cancellationToken) =>
        db.StatusChanges.SingleOrDefaultAsync(item => item.Token == token, cancellationToken);

    /// <summary>
    ///     Sends what <paramref name="changes" /> hold, in the same queries however many there are; of one whose task has been opened or closed again since, tells only of a late
    ///     Milestone and keeps the other notices held.
    /// </summary>
    private async Task SendWhileStandingAsync(IReadOnlyList<StatusChange> changes, CancellationToken cancellationToken)
    {
        List<StatusChange> held = changes.Where(change => change.IsNoticeHeld).ToList();
        if (held.Count == 0)
            return;

        await milestones.TellHeldAsync(held, cancellationToken);
        long[] taskIds = held.Select(change => change.TaskId).Distinct().ToArray();
        IReadOnlyDictionary<long, long> lastEntries = await ReadLastOpenedOrClosedAsync(taskIds, cancellationToken);
        Dictionary<long, TaskItem> changed = await db.Tasks.Include(row => row.Project).Where(row => taskIds.Contains(row.Id)).ToDictionaryAsync(row => row.Id, cancellationToken);
        List<StatusChange> standing = held.Where(change => changed.ContainsKey(change.TaskId) && lastEntries.GetValueOrDefault(change.TaskId) <= change.ActivityIds.Max()).ToList();
        foreach (StatusChange change in standing)
            change.IsNoticeHeld = false;

        await notices.ProduceToRequestersAsync(TasksOf(change => change.IsDecline), NoticeKind.Declined, cancellationToken);
        await notices.ProduceToRequestersAsync(TasksOf(change => change.IsMerge), NoticeKind.MergedAsDuplicate, cancellationToken);
        await expected.TellCompletedAsync(Completions(), cancellationToken);
        await dependencies.TellReleasedAsync(standing, cancellationToken);
        return;

        List<TaskItem> TasksOf(Func<StatusChange, bool> isOfKind) => standing.Where(isOfKind).Select(change => changed[change.TaskId]).ToList();

        List<TaskCompletion> Completions() =>
            standing.Where(change => change.DidComplete && changed[change.TaskId].Status.IsReached()).Select(change => new TaskCompletion(changed[change.TaskId], change.IsMilestone)).ToList();
    }

    /// <summary>When the last offer to undo a later status change of the same task ends; null when none is open.</summary>
    private Task<DateTimeOffset?> FindLaterExpiryAsync(StatusChange change, CancellationToken cancellationToken) =>
        db.StatusChanges.Where(item => item.TaskId == change.TaskId && item.Id > change.Id).FindLastExpiryAsync(clock.GetUtcNow(), cancellationToken);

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

    /// <summary>The id of the last activity entry that opened or closed each of the tasks with <paramref name="taskIds" />, by the id of the task, leaving out those never closed.</summary>
    private async Task<IReadOnlyDictionary<long, long>> ReadLastOpenedOrClosedAsync(long[] taskIds, CancellationToken cancellationToken) =>
        await db.TaskActivities
            .Where(entry => taskIds.Contains(entry.TaskId) && entry.Kind == ActivityKind.StatusChanged
                            && WorkStatusExtensions.CLOSED_NAMES.Contains(entry.From!) != WorkStatusExtensions.CLOSED_NAMES.Contains(entry.To!))
            .GroupBy(entry => entry.TaskId)
            .Select(entries => new { TaskId = entries.Key, LastId = entries.Max(entry => entry.Id) })
            .ToDictionaryAsync(last => last.TaskId, last => last.LastId, cancellationToken);

    /// <summary>The activity entries of the task recorded after those of <paramref name="change" />.</summary>
    private IQueryable<TaskActivity> EntriesAfter(StatusChange change)
    {
        long last = change.ActivityIds.Max();
        return db.TaskActivities.Where(entry => entry.TaskId == change.TaskId && entry.Id > last);
    }

    /// <summary>Ends the question that undoing <paramref name="change" /> put back on <paramref name="task" /> when its Requester has answered it since, telling of the answer.</summary>
    private async Task EndQuestionAsync(TaskItem task, StatusChange change, CancellationToken cancellationToken)
    {
        if (task.QuestionAsker.IsNobody)
            return;

        Comment? answer = await db.Comments.Include(comment => comment.Mentions)
            .Where(comment => comment.TaskId == task.Id && comment.AuthorId == task.RequesterId && comment.DeletedAt == null)
            .Where(comment => comment.CreatedAt > change.ClosedAtAfter)
            .OrderBy(comment => comment.CreatedAt).ThenBy(comment => comment.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (answer is not null)
            await answers.TakeAsync(task, answer, cancellationToken);
    }
}
