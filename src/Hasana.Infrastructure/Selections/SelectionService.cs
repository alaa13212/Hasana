using Hasana.Application.Deletion;
using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.Validation;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Tasks;

namespace Hasana.Infrastructure.Selections;

internal sealed class SelectionService(
    ISelectionReader reader,
    IWorkChanges changes,
    ITaskReviews reviews,
    ITaskStatuses statuses,
    ITaskTagging tagging,
    ITaskFollowing following,
    IDeletionService deletion) : ISelectionService
{
    public async Task<SelectionStanding> GetStandingAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken)
    {
        SelectedTasks tasks = await reader.ReadAsync(IdsOf(taskIds), cancellationToken);
        SelectedReviews reviewed = await reader.ReadReviewsAsync(tasks, cancellationToken);
        SelectedTags selectedTags = await reader.ReadTagsAsync(tasks, cancellationToken);
        SelectedRemoval removal = await reader.ReadRemovalAsync(tasks, cancellationToken);
        IReadOnlySet<long> waitingIds = await reader.ReadWaitingIdsAsync(tasks, cancellationToken);
        Dictionary<SelectionAction, IReadOnlyList<BlockingTask>> blocking = new()
        {
            [SelectionAction.MarkComplete] = reviewed.BlockingOf(WorkStatus.Done),
            [SelectionAction.SetToDo] = reviewed.BlockingOf(WorkStatus.ToDo),
            [SelectionAction.SetInProgress] = reviewed.BlockingOf(WorkStatus.InProgress),
            [SelectionAction.Follow] = await FindBlockingFollowAsync(tasks, cancellationToken),
            [SelectionAction.StopFollowing] = tasks.BlockingBy(_ => null),
            [SelectionAction.Delete] = removal.BlockingOf(tasks),
        };
        return SelectionStanding.From(new SelectionReadout(blocking, selectedTags.StandingOn(tasks), await reader.ReadLinksAsync(tasks, cancellationToken))
        {
            SubtaskCount = removal.SubtaskCount,
            WaitingToStartCount = reviewed.IdsNotAt(WorkStatus.InProgress).Count(waitingIds.Contains),
            WaitingToCompleteCount = reviewed.IdsNotAt(WorkStatus.Done).Count(waitingIds.Contains),
        });
    }

    public async Task SetStatusAsync(SelectionStatusForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        if (form.Status.IsOnReviewPath())
            throw new RefusedException(Refusal.StatusNotSetByHand);

        await ChangeAsync(form.TaskIds, async tasks =>
        {
            SelectedReviews reviewed = new(tasks, await reviews.FindStatesAsync(tasks.Readable.Values.ToList(), cancellationToken));
            RefuseWhenBlocked(reviewed.BlockingOf(form.Status));
            foreach (long taskId in reviewed.IdsNotAt(form.Status).Order())
                await SetStatusAsync(taskId, new SelectedStatus(form.Status, reviewed.States[taskId]), cancellationToken);
        }, cancellationToken);
    }

    public Task AddTagAsync(SelectionTagForm form, CancellationToken cancellationToken) =>
        ChangeAsync(form.TaskIds, async tasks =>
        {
            SelectedTags selectedTags = await reader.ReadTagsAsync(tasks, cancellationToken);
            RefuseWhenBlocked(selectedTags.BlockingAdd(tasks, form.TagId));
            await tagging.PutOnAsync(form.TagId, tasks.Ids, cancellationToken);
        }, cancellationToken);

    public Task RemoveTagAsync(SelectionTagForm form, CancellationToken cancellationToken) =>
        ChangeAsync(form.TaskIds, async tasks =>
        {
            SelectedTags selectedTags = await reader.ReadTagsAsync(tasks, cancellationToken);
            RefuseWhenBlocked(selectedTags.BlockingRemove(tasks, form.TagId));
            if (selectedTags.Listed.All(tag => tag.Id != form.TagId))
                throw new RefusedException(Refusal.UnknownTag);

            await tagging.TakeOffAsync(form.TagId, tasks.Ids.Where(id => selectedTags.Has(id, form.TagId)).ToList(), cancellationToken);
        }, cancellationToken);

    public Task FollowAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken) =>
        ChangeAsync(taskIds, async tasks =>
        {
            RefuseWhenBlocked(await FindBlockingFollowAsync(tasks, cancellationToken));
            await following.FollowAsync(tasks.Ids, cancellationToken);
        }, cancellationToken);

    public Task StopFollowingAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken) =>
        ChangeAsync(taskIds, async tasks =>
        {
            RefuseWhenBlocked(tasks.BlockingBy(_ => null));
            await following.StopAsync(tasks.Ids, cancellationToken);
        }, cancellationToken);

    public Task DeleteAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken) =>
        changes.ChangeTogetherAsync(async () =>
        {
            long[] topIds = [];
            await ChangeAsync(taskIds, async tasks =>
            {
                SelectedRemoval removal = await reader.ReadRemovalAsync(tasks, cancellationToken);
                RefuseWhenBlocked(removal.BlockingOf(tasks));
                topIds = tasks.Ids.Except(removal.CoveredIds).Order().ToArray();
            }, cancellationToken);
            foreach (long taskId in topIds)
                await deletion.DeleteTaskAsync(taskId, cancellationToken);
        }, cancellationToken);

    /// <summary><paramref name="taskIds" /> with each id once; refuses more than a Selection holds.</summary>
    private static long[] IdsOf(IReadOnlyList<long> taskIds)
    {
        long[] ids = taskIds.Distinct().ToArray();
        return ids.Length <= SelectionLimits.MAX_TASKS ? ids : throw new RefusedException(Refusal.TooManySelected);
    }

    private static void RefuseWhenBlocked(IReadOnlyList<BlockingTask> blocking)
    {
        if (blocking.Count > 0)
            throw new SelectionRefusedException(blocking);
    }

    /// <summary>Holds the tasks and has <paramref name="change" /> refuse or change them as they then stand, in one transaction.</summary>
    private Task ChangeAsync(IReadOnlyList<long> taskIds, Func<SelectedTasks, Task> change, CancellationToken cancellationToken)
    {
        long[] ids = IdsOf(taskIds);
        return changes.ChangeTasksAsync(ids, async () => await change(await reader.ReadAsync(ids, cancellationToken)), cancellationToken);
    }

    /// <summary>The tasks the caller may not make themselves a follower of.</summary>
    private async Task<IReadOnlyList<BlockingTask>> FindBlockingFollowAsync(SelectedTasks tasks, CancellationToken cancellationToken)
    {
        IReadOnlySet<long> notAllowed = await following.FindNotAllowedAsync(tasks.Ids, cancellationToken);
        return tasks.BlockingBy(task => notAllowed.Contains(task.Id) ? Refusal.FollowingNotAllowed : null);
    }

    /// <summary>Sets the status of one task with its follow-ups, and saves it when it closed or reopened, which the follow-ups of the next task read.</summary>
    private async Task SetStatusAsync(long taskId, SelectedStatus change, CancellationToken cancellationToken)
    {
        TaskItem task = await reader.FindReadableAsync(taskId, cancellationToken);
        bool isClosedBefore = task.IsClosed;
        await statuses.SetByHandAsync(new StatusByHand(task, change.Reviews, change.Status) { IsInSelection = true }, cancellationToken);
        if (task.IsClosed != isClosedBefore)
            await changes.SaveSoFarAsync(cancellationToken);
    }

    /// <summary>The status to give a task of a Selection, whose reviews stand as <paramref name="Reviews" /> says.</summary>
    private readonly record struct SelectedStatus(WorkStatus Status, TaskReviewState Reviews);
}
