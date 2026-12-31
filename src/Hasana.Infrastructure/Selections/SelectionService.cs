using Hasana.Application.Deletion;
using Hasana.Application.MyWork;
using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.MyWork;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Shifting;
using Hasana.Infrastructure.Tasks;

namespace Hasana.Infrastructure.Selections;

internal sealed class SelectionService(
    ISelectionReader reader,
    IWorkChanges changes,
    ITaskReviews reviews,
    ITaskStatuses statuses,
    ITaskTagging tagging,
    ITaskFollowing following,
    IDeletionService deletion,
    ITaskHands hands,
    ISelectedDates dates,
    ITaskService taskService,
    ICustomFieldService fields,
    ITaskHomeService homes,
    ITaskHomeMoves homeMoves,
    IMyTaskMoves myTasks,
    IDateShifts shifts,
    ISharedReads reads) : ISelectionService
{
    public async Task<SelectionStanding> GetStandingAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken)
    {
        SelectedTasks tasks = await reader.ReadAsync(SelectedTasks.IdsOf(taskIds), cancellationToken);
        SelectedReviews reviewed = await reader.ReadReviewsAsync(tasks, cancellationToken);
        SelectedTags selectedTags = await reader.ReadTagsAsync(tasks, cancellationToken);
        SelectedRemoval removal = await reader.ReadRemovalAsync(tasks, cancellationToken);
        SelectedRights rights = await reader.ReadRightsAsync(tasks, cancellationToken);
        SelectedProjects selectedProjects = await reader.ReadProjectsAsync(tasks, cancellationToken);
        IReadOnlySet<long> waitingIds = await reader.ReadWaitingIdsAsync(tasks, cancellationToken);
        Dictionary<SelectionAction, IReadOnlyList<BlockingTask>> blocking = new(rights.ListBlocking())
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
            NotStartedCount = reviewed.CountAt(WorkStatus.ToDo),
            InProgressCount = reviewed.CountAt(WorkStatus.InProgress),
            CompletedCount = reviewed.CountAt(WorkStatus.Done),
            FollowedCount = await reader.CountFollowedAsync(tasks, cancellationToken),
            WaitingToStartCount = reviewed.IdsNotAt(WorkStatus.InProgress).Count(waitingIds.Contains),
            WaitingToCompleteCount = reviewed.IdsNotAt(WorkStatus.Done).Count(waitingIds.Contains),
            MissingExpectedCount = reviewed.IdsNotAt(WorkStatus.Done).Count(id => reviewed.States[id].Missing.Any()),
            Fields = await reader.ReadFieldsAsync(selectedProjects.SharedIds, cancellationToken),
            Projects = selectedProjects.ListStanding(),
        });
    }

    public async Task<SelectionStatusResult> SetStatusAsync(SelectionStatusForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        if (form.Status.IsOnReviewPath())
            throw new RefusedException(Refusal.StatusNotSetByHand);

        SelectionStatusResult result = SelectionStatusResult.NONE;
        await ChangeAsync(form.TaskIds, async tasks =>
        {
            SelectedReviews reviewed = new(tasks, await reviews.FindStatesAsync(tasks.Readable.Values.ToList(), cancellationToken));
            SelectedTasks.RefuseWhenBlocked(reviewed.BlockingOf(form.Status));
            result = await SetStatusesAsync(reviewed, new SelectedStatus(form.Status) { IsNoticeHeld = form.IsNoticeHeld }, cancellationToken);
        }, cancellationToken);
        return result;
    }

    public Task AddTagAsync(SelectionTagForm form, CancellationToken cancellationToken) =>
        ChangeAsync(form.TaskIds, async tasks =>
        {
            SelectedTags selectedTags = await reader.ReadTagsAsync(tasks, cancellationToken);
            SelectedTasks.RefuseWhenBlocked(selectedTags.BlockingAdd(tasks, form.TagId));
            await tagging.PutOnAsync([form.TagId], tasks.Ids, cancellationToken);
        }, cancellationToken);

    public Task RemoveTagAsync(SelectionTagForm form, CancellationToken cancellationToken) =>
        ChangeAsync(form.TaskIds, async tasks =>
        {
            SelectedTags selectedTags = await reader.ReadTagsAsync(tasks, cancellationToken);
            SelectedTasks.RefuseWhenBlocked(selectedTags.BlockingRemove(tasks, form.TagId));
            if (selectedTags.Listed.All(tag => tag.Id != form.TagId))
                throw new RefusedException(Refusal.UnknownTag);

            await tagging.TakeOffAsync(form.TagId, tasks.Ids.Where(id => selectedTags.Has(id, form.TagId)).ToList(), cancellationToken);
        }, cancellationToken);

    public Task FollowAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken) =>
        ChangeAsync(taskIds, async tasks =>
        {
            SelectedTasks.RefuseWhenBlocked(await FindBlockingFollowAsync(tasks, cancellationToken));
            await following.FollowAsync(tasks.Ids, cancellationToken);
        }, cancellationToken);

    public Task StopFollowingAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken) =>
        ChangeAsync(taskIds, async tasks =>
        {
            SelectedTasks.RefuseWhenBlocked(tasks.BlockingBy(_ => null));
            await following.StopAsync(tasks.Ids, cancellationToken);
        }, cancellationToken);

    public Task DeleteAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken) =>
        changes.ChangeTogetherAsync(async () =>
        {
            long[] topIds = [];
            await ChangeAsync(taskIds, async tasks =>
            {
                SelectedRemoval removal = await reader.ReadRemovalAsync(tasks, cancellationToken);
                SelectedTasks.RefuseWhenBlocked(removal.BlockingOf(tasks));
                topIds = tasks.Ids.Except(removal.CoveredIds).Order().ToArray();
            }, cancellationToken);
            foreach (long taskId in topIds)
                await deletion.DeleteTaskAsync(taskId, cancellationToken);
        }, cancellationToken);

    public async Task<IReadOnlyList<TeamChoice>> GetAssigneesAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken)
    {
        SelectedTasks tasks = await reader.ReadAsync(SelectedTasks.IdsOf(taskIds), cancellationToken);
        return tasks.Readable.Count < tasks.Ids.Count ? [] : await hands.ListChoicesForAllAsync(tasks.Readable.Values.ToList(), cancellationToken);
    }

    public Task AssignAsync(SelectionAssignmentForm form, CancellationToken cancellationToken)
    {
        return form.PersonId is null ? ChangeAsync(form.TaskIds, AssignEachAsync, cancellationToken) : ChangeAcceptingAsync(new Accepting(form.TaskIds, form.DueDate), AssignEachAsync, cancellationToken);

        Task AssignEachAsync(SelectedTasks tasks) => tasks.ChangeEachAsync(
            task => IsAssignedAs(task, form),
            task => hands.AssignInSelectionAsync(new AssignTaskForm { TaskId = task.Id, PersonId = form.PersonId, TeamId = form.PersonId is null ? form.TeamId ?? task.AssigningTeamId : form.TeamId, DueDate = task.IsInIntake ? form.DueDate : null }, cancellationToken));
    }

    public Task<SelectionDatesResult> ChangeDatesAsync(SelectionDatesForm form, CancellationToken cancellationToken) => dates.ChangeAsync(form, cancellationToken);

    public Task SetRequestedDateAsync(SelectionRequestedDateForm form, CancellationToken cancellationToken) =>
        ChangeAsync(form.TaskIds, tasks => tasks.ChangeEachAsync(
            task => task.RequestedDate == form.Date,
            task => taskService.SetRequestedDateAsync(new TaskDateForm { TaskId = task.Id, Date = form.Date }, cancellationToken)), cancellationToken);

    public Task SetFieldValueAsync(SelectionFieldForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return ChangeAsync(form.TaskIds, async tasks =>
        {
            IReadOnlySet<long> atValue = await reader.FindAtValueAsync(tasks, form, cancellationToken);
            await tasks.ChangeEachAsync(
                task => atValue.Contains(task.Id),
                task => fields.SetFieldValueAsync(FormOf(task), cancellationToken));
        }, cancellationToken);

        SetFieldValueForm FormOf(TaskItem task)
        {
            SetFieldValueForm single = new() { TaskId = task.Id, FieldId = form.FieldId };
            single.Take(form.ToAnswer());
            return single;
        }
    }

    public Task MoveAsync(SelectionMoveForm form, CancellationToken cancellationToken) =>
        ChangeInProjectAsync(new SelectionProjectForm { TaskIds = form.TaskIds, ProjectId = form.ProjectId }, async listed =>
        {
            SelectedTasks.RefuseWhenBlocked(listed.Tasks.BlockingBy(task => listed.RefusalOfPlace(task, form.ProjectId)));
            List<long> moving = listed.Tasks.Ids.Where(id => form.IsDropped || listed.HomeOf(id, form.ProjectId)!.SectionId != form.SectionId).ToList();
            await homeMoves.MoveTogetherAsync(new TaskHomesMove(form.ProjectId, moving, form.IsDropped ? form : new SelectionMoveForm { SectionId = form.SectionId }), cancellationToken);
        }, cancellationToken);

    public Task MoveMyTasksAsync(SelectionMyTasksMoveForm form, CancellationToken cancellationToken)
    {
        long[] ids = SelectedTasks.IdsOf(form.TaskIds);
        MyTasksMove move = new(ids, new MoveMyTaskForm { SectionId = form.SectionId, BeforeTaskId = form.IsDropped ? form.BeforeTaskId : null, IsOnTop = !form.IsDropped }) { ShouldLeaveThoseIn = !form.IsDropped };
        return changes.ChangeTogetherAsync(async () =>
        {
            if (await myTasks.MoveTogetherAsync(move, cancellationToken) is not { Count: > 0 } missing)
                return;

            SelectedTasks tasks = await reader.ReadAsync(ids, cancellationToken);
            SelectedTasks.RefuseWhenBlocked(tasks.BlockingBy(task => missing.Contains(task.Id) ? Refusal.NotOnMyTasks : null));
        }, cancellationToken);
    }

    public Task AddToProjectAsync(SelectionHomeForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long projectId = form.ProjectId!.Value;
        return ChangeInProjectAsync(new SelectionProjectForm { TaskIds = form.TaskIds, ProjectId = projectId }, async listed =>
        {
            IReadOnlySet<long> coveredIds = await reader.FindCoveredIdsAsync(listed.Tasks, cancellationToken);
            await listed.Tasks.ChangeEachAsync(
                task => listed.IsListed(task.Id, projectId) || coveredIds.Contains(task.Id),
                task => homes.AddHomeAsync(new AddHomeForm { TaskId = task.Id, ProjectId = projectId, SectionId = form.SectionId }, cancellationToken));
        }, cancellationToken);
    }

    public Task RemoveFromProjectAsync(SelectionProjectForm form, CancellationToken cancellationToken) =>
        ChangeInProjectAsync(form, listed => listed.Tasks.ChangeEachAsync(task => !listed.IsListed(task.Id, form.ProjectId), task =>
        {
            listed.RefuseInherited(task.Id, form.ProjectId);
            return homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = task.Id, ProjectId = form.ProjectId }, cancellationToken);
        }), cancellationToken);

    public Task ForwardAsync(SelectionTeamForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return PassOnAsync(new Passing(form.TaskIds, task => new TaskHandIntentionBase.Forward(new SendToTeamForm { TaskId = task.Id, TeamId = form.TeamId }))
        {
            IsLeft = task => task.IsInIntake && task.AssigneeTeamId == form.TeamId,
        }, cancellationToken);
    }

    public Task ClaimAsync(SelectionClaimForm form, CancellationToken cancellationToken) =>
        ChangeAcceptingAsync(new Accepting(form.TaskIds, form.DueDate), tasks => tasks.ChangeEachAsync(_ => false, task => hands.ChangeAsync(new TaskHandIntentionBase.Claim(task.Id) { DueDate = form.DueDate }, cancellationToken)), cancellationToken);

    public async Task<SelectionStatusResult> DeclineAsync(SelectionDeclineForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        SelectionStatusResult result = SelectionStatusResult.NONE;
        await ChangeAsync(form.TaskIds, async tasks =>
        {
            SelectedRights rights = await reader.ReadRightsAsync(tasks, cancellationToken);
            SelectedTasks.RefuseWhenBlocked(rights.BlockingOf(SelectionAction.Decline));
            SelectedReviews reviewed = new(tasks, await reviews.FindStatesAsync(tasks.Readable.Values.ToList(), cancellationToken));
            result = await SetStatusesAsync(reviewed, new SelectedStatus(WorkStatus.Rejected) { DeclineReason = form.Reason.Trim(), IsNoticeHeld = form.IsNoticeHeld }, cancellationToken);
        }, cancellationToken);
        return result;
    }

    public Task ReturnToIntakeAsync(SelectionReturnForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return PassOnAsync(new Passing(form.TaskIds, task => new TaskHandIntentionBase.Return(new ReturnTaskForm { TaskId = task.Id, Note = form.Note })), cancellationToken);
    }

    public Task HandOffAsync(SelectionTeamForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return PassOnAsync(new Passing(form.TaskIds, task => new TaskHandIntentionBase.HandOff(new SendToTeamForm { TaskId = task.Id, TeamId = form.TeamId })), cancellationToken);
    }

    /// <summary>Whether <paramref name="task" /> is assigned as <paramref name="form" /> asks already.</summary>
    private static bool IsAssignedAs(TaskItem task, SelectionAssignmentForm form) =>
        task.AssigneeId == form.PersonId && (form.TeamId is null || form.TeamId == task.AssigneeTeamId) && (form.PersonId is not null || task.SuggestedAssigneeId is null);

    /// <summary>Holds the tasks and has <paramref name="change" /> refuse or change them as they then stand, in one transaction.</summary>
    private Task ChangeAsync(IReadOnlyList<long> taskIds, Func<SelectedTasks, Task> change, CancellationToken cancellationToken)
    {
        long[] ids = SelectedTasks.IdsOf(taskIds);
        return changes.ChangeTasksAsync(ids, () => ReadAndChangeAsync(ids, change, cancellationToken), cancellationToken);
    }

    /// <summary>As <see cref="ChangeAsync" />, for a change that accepts those waiting in an Intake, holding the tasks downstream of those it pushes later before it.</summary>
    private Task ChangeAcceptingAsync(Accepting accepting, Func<SelectedTasks, Task> change, CancellationToken cancellationToken)
    {
        long[] ids = SelectedTasks.IdsOf(accepting.TaskIds);
        ShiftRoots roots = new(ids, async () => await hands.FindPushedByAcceptingAsync((await reader.ReadAsync(ids, cancellationToken)).Readable.Values.ToList(), accepting.DueDate, cancellationToken));
        return shifts.ChangeWithDependentsAsync(roots, _ => ReadAndChangeAsync(ids, change, cancellationToken), cancellationToken);
    }

    /// <summary>Reads the tasks, which are held, and has <paramref name="change" /> refuse or change them, reading what its steps share once.</summary>
    private Task ReadAndChangeAsync(long[] ids, Func<SelectedTasks, Task> change, CancellationToken cancellationToken) =>
        reads.ShareAsync(async () => await change(await reader.ReadAsync(ids, cancellationToken)));

    /// <summary>As <see cref="ChangeAsync" />, holding the project of <paramref name="selected" /> before the tasks; refuses unless the caller works on it.</summary>
    private Task ChangeInProjectAsync(SelectionProjectForm selected, Func<SelectedProjects, Task> change, CancellationToken cancellationToken) =>
        changes.ChangeProjectAsync(selected.ProjectId, () => ChangeAsync(selected.TaskIds, async tasks => await change(await reader.ReadProjectsAsync(tasks, cancellationToken)), cancellationToken), cancellationToken);

    private Task PassOnAsync(Passing passing, CancellationToken cancellationToken) =>
        ChangeAsync(passing.TaskIds, tasks => tasks.ChangeEachAsync(passing.IsLeft, task => hands.ChangeAsync(passing.IntentionFor(task), cancellationToken)), cancellationToken);

    /// <summary>The tasks the caller may not make themselves a follower of.</summary>
    private async Task<IReadOnlyList<BlockingTask>> FindBlockingFollowAsync(SelectedTasks tasks, CancellationToken cancellationToken)
    {
        IReadOnlySet<long> notAllowed = await following.FindNotAllowedAsync(tasks.Ids, cancellationToken);
        return tasks.BlockingBy(task => notAllowed.Contains(task.Id) ? Refusal.FollowingNotAllowed : null);
    }

    /// <summary>Makes <paramref name="change" /> to each task that has another status, with its follow-ups, saving one that closed or reopened, which the follow-ups of the next task read.</summary>
    private async Task<SelectionStatusResult> SetStatusesAsync(SelectedReviews reviewed, SelectedStatus change, CancellationToken cancellationToken)
    {
        long[] taskIds = reviewed.IdsNotAt(change.Status).Order().ToArray();
        List<StatusChangeResult> made = [];
        bool isEachClosedBefore = true;
        foreach (long taskId in taskIds)
        {
            TaskItem task = await reader.FindReadableAsync(taskId, cancellationToken);
            bool isClosedBefore = task.IsClosed;
            isEachClosedBefore &= isClosedBefore;
            StatusByHand byHand = new(task, reviewed.States[taskId], change.Status) { IsInSelection = true, DeclineReason = change.DeclineReason, IsNoticeHeld = change.IsNoticeHeld };
            made.Add(await statuses.SetByHandAsync(byHand, cancellationToken));
            if (task.IsClosed != isClosedBefore)
                await changes.SaveSoFarAsync(cancellationToken);
        }

        return SelectionStatusResult.From(new SelectionStatusReadout(made)
        {
            IsEachClosedBefore = isEachClosedBefore,
            OpenSubtaskCount = change.Status == WorkStatus.Done ? await statuses.CountOpenSubtasksAsync(taskIds, cancellationToken) : 0,
        });
    }

    /// <summary>The tasks to give to a person, and the Due date for those that wait in an Intake; null when none is named.</summary>
    private readonly record struct Accepting(IReadOnlyList<long> TaskIds, DateOnly? DueDate);

    /// <summary>What passes the tasks with <paramref name="TaskIds" /> to other hands, one intention for each.</summary>
    private sealed record Passing(IReadOnlyList<long> TaskIds, Func<TaskItem, TaskHandIntentionBase> IntentionFor)
    {
        /// <summary>Whether a task is in the hands it would pass to already.</summary>
        public Func<TaskItem, bool> IsLeft { get; init; } = _ => false;
    }

    /// <summary>The status to give the tasks of a Selection.</summary>
    private readonly record struct SelectedStatus(WorkStatus Status)
    {
        /// <summary>Why the tasks are declined in triage; null for any other change.</summary>
        public string? DeclineReason { get; init; }

        /// <summary>Whether the notices wait until the person closes the offer to undo the change.</summary>
        public bool IsNoticeHeld { get; init; }
    }
}
