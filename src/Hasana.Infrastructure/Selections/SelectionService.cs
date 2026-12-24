using Hasana.Application.Deletion;
using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Extensions;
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
    ITagService tags,
    IFollowerService followers,
    IDeletionService deletion) : ISelectionService
{
    public async Task<SelectionStanding> GetStandingAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken)
    {
        SelectedTasks tasks = await reader.ReadAsync(IdsOf(taskIds), cancellationToken);
        SelectedReviews reviewed = await reader.ReadReviewsAsync(tasks, cancellationToken);
        SelectedTags worn = await reader.ReadTagsAsync(tasks, cancellationToken);
        SelectedRemoval removal = await reader.ReadRemovalAsync(tasks, cancellationToken);
        IReadOnlyList<BlockingTask> unreadable = tasks.BlockingBy(_ => null);
        BlockedAction[] actions =
        [
            new(SelectionAction.MarkComplete, reviewed.BlockingOf(WorkStatus.Done)),
            new(SelectionAction.SetToDo, reviewed.BlockingOf(WorkStatus.ToDo)),
            new(SelectionAction.SetInProgress, reviewed.BlockingOf(WorkStatus.InProgress)),
            new(SelectionAction.Follow, unreadable),
            new(SelectionAction.StopFollowing, unreadable),
            new(SelectionAction.Delete, removal.BlockingOf(tasks)),
        ];
        return new SelectionStanding(actions.Where(action => action.Tasks.Count > 0).ToList(),
            worn.Listed.Select(tag => new SelectionTag(tag, tasks.Readable.Keys.Count(id => worn.Has(id, tag.Id)), worn.BlockingAdd(tasks, tag.Id), worn.BlockingRemove(tasks, tag.Id))).ToList(),
            removal.SubtaskCount)
        {
            Links = await reader.ReadLinksAsync(tasks, cancellationToken),
        };
    }

    public async Task SetStatusAsync(SelectionStatusForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        if (form.Status.IsOnReviewPath())
            throw new RefusedException(Refusal.StatusNotSetByHand);

        await ChangeEachAsync(new SelectionChange(form.TaskIds, async tasks =>
        {
            SelectedReviews reviewed = await reader.ReadReviewsAsync(tasks, cancellationToken);
            RefuseWhenBlocked(reviewed.BlockingOf(form.Status));
            return reviewed.IdsNotAt(form.Status);
        }, taskId => SetStatusAsync(taskId, form.Status, cancellationToken)), cancellationToken);
    }

    public Task AddTagAsync(SelectionTagForm form, CancellationToken cancellationToken) =>
        ChangeEachAsync(new SelectionChange(form.TaskIds, async tasks =>
        {
            SelectedTags worn = await reader.ReadTagsAsync(tasks, cancellationToken);
            RefuseWhenBlocked(worn.BlockingAdd(tasks, form.TagId));
            return tasks.Ids.Where(id => !worn.Has(id, form.TagId));
        }, taskId => tags.AddTagAsync(new AddTagForm { TaskId = taskId, TagId = form.TagId }, cancellationToken)), cancellationToken);

    public Task RemoveTagAsync(SelectionTagForm form, CancellationToken cancellationToken) =>
        ChangeEachAsync(new SelectionChange(form.TaskIds, async tasks =>
        {
            SelectedTags worn = await reader.ReadTagsAsync(tasks, cancellationToken);
            RefuseWhenBlocked(worn.BlockingRemove(tasks, form.TagId));
            return tasks.Ids.Where(id => worn.Has(id, form.TagId));
        }, taskId => tags.RemoveTagAsync(new RemoveTagForm { TaskId = taskId, TagId = form.TagId }, cancellationToken)), cancellationToken);

    public Task FollowAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken) =>
        ChangeEachAsync(new SelectionChange(taskIds, AllWhenReadable, taskId => followers.FollowTaskAsync(taskId, cancellationToken)), cancellationToken);

    public Task StopFollowingAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken) =>
        ChangeEachAsync(new SelectionChange(taskIds, AllWhenReadable, taskId => followers.UnfollowTaskAsync(taskId, cancellationToken)), cancellationToken);

    public Task DeleteAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken) =>
        ChangeEachAsync(new SelectionChange(taskIds, async tasks =>
        {
            SelectedRemoval removal = await reader.ReadRemovalAsync(tasks, cancellationToken);
            RefuseWhenBlocked(removal.BlockingOf(tasks));
            return tasks.Ids.Where(id => !removal.CoveredIds.Contains(id));
        }, taskId => deletion.DeleteTaskAsync(taskId, cancellationToken)), cancellationToken);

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

    private static Task<IEnumerable<long>> AllWhenReadable(SelectedTasks tasks)
    {
        RefuseWhenBlocked(tasks.BlockingBy(_ => null));
        return Task.FromResult<IEnumerable<long>>(tasks.Ids);
    }

    /// <summary>Holds the tasks of <paramref name="selected" />, has it refuse or pick those to change, and changes each, all in one transaction.</summary>
    private Task ChangeEachAsync(SelectionChange selected, CancellationToken cancellationToken)
    {
        long[] ids = IdsOf(selected.TaskIds);
        return changes.ChangeTogetherAsync(async () =>
        {
            SelectedTasks tasks = null!;
            long[] pickedIds = [];
            await changes.ChangeTasksAsync(ids, async () =>
            {
                tasks = await reader.ReadAsync(ids, cancellationToken);
                pickedIds = (await selected.PickAsync(tasks)).Order().ToArray();
            }, cancellationToken);
            foreach (long taskId in pickedIds)
            {
                try
                {
                    await selected.ChangeAsync(taskId);
                }
                catch (RefusedException refused)
                {
                    throw new SelectionRefusedException([new BlockingTask(taskId, tasks.Readable[taskId].Name, refused.Reason)]);
                }
            }
        }, cancellationToken);
    }

    private Task SetStatusAsync(long taskId, WorkStatus status, CancellationToken cancellationToken) =>
        changes.ChangeTaskAsync(taskId, async task =>
            await statuses.SetByHandAsync(new StatusByHand(task, await reviews.FindStateAsync(task, cancellationToken), status) { IsInSelection = true }, cancellationToken), cancellationToken);
}
