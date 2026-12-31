using Hasana.Application.Agents;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Validation;
using Hasana.Domain.Comments;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Dependencies;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Portfolios;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Shifting;
using Hasana.Infrastructure.Tasks;
using Hasana.Infrastructure.TaskTemplates;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentWriter(ITaskService tasks, ITaskDateService dates, ITaskHomeService homes, ITagService tags, ICustomFieldService fields, IDependencyEdits dependencyEdits, IDateShifts shifts, ICommentService comments, IProjectOverviewService overviews, IRelatedTaskService related, IProjectService projects, IAgentAttachments attachments, IStatusUpdateService statusUpdates, IStatusUpdateCommentService statusUpdateComments, IPortfolioService portfolios, IPortfolioFieldService portfolioFields, IPortfolioFieldReader portfolioFieldReader, ITaskAccess access, IWorkChanges changes, ISelectionService selections, IAgentTaskListUpdate listUpdate, ITaskTemplateService templates, ITaskTemplateAccess templateAccess, IProjectAccess projectAccess, IExpectedDeliverables expected) : IAgentWriter
{
    /// <summary>What the files and links of a comment are called together.</summary>
    private const string COMMENT_ATTACHMENTS = "filesAndLinks";

    /// <summary>Creates the task, sending its Due date and Repeat before any hand-off when the caller may set them then, else after it, and its Start date after, as Intake refuses one.</summary>
    public async Task<AgentMadeTask> CreateTaskAsync(NewAgentTask task, CancellationToken cancellationToken)
    {
        AgentList.RequireWithinLimits(new AgentList(nameof(task.Files), task.Files?.Count), new AgentList(nameof(task.Links), task.Links?.Count), WeekdaysOf(task.Repeat));
        if (task.TemplateId is { } templateId)
            return await CreateFromTemplateAsync(task, templateId, cancellationToken);

        IReadOnlyList<FileIntake> files = await attachments.DecodeAsync(task.Files ?? [], cancellationToken);
        QuickAddForm added = new() { ProjectId = task.ProjectId, SectionId = task.SectionId, Name = task.Name };
        RefusalRules.Enforce(added);
        await projectAccess.RequireWorkOnProjectAsync(task.ProjectId, cancellationToken);
        await attachments.RequireAsync(null, task.Links ?? [], cancellationToken);
        long id = 0;
        await attachments.ChangeWithFilesAsync(files, async stored =>
        {
            id = await tasks.QuickAddAsync(added, cancellationToken);
            if (!string.IsNullOrWhiteSpace(task.Description))
                await tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = id, Description = task.Description }, cancellationToken);

            if (task.IsMilestone)
                await tasks.SetMilestoneAsync(new MilestoneForm { TaskId = id, IsMilestone = true }, cancellationToken);

            bool isDatedFirst = task.RequestToTeamId is null || (await tasks.GetTaskAsync(id, cancellationToken)).CanEditDueDate;
            if (isDatedFirst)
                await SetDueDateAndRepeatAsync(id, task, cancellationToken);

            if (task.RequestToTeamId is { } teamId)
                await tasks.AssignTaskAsync(new AssignTaskForm { TaskId = id, TeamId = teamId }, cancellationToken);

            if (!isDatedFirst)
                await SetDueDateAndRepeatAsync(id, task, cancellationToken);

            if (task.StartDate is { } start)
                await dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(id, start), cancellationToken);

            AttachmentPlace place = new() { TaskId = id };
            await attachments.LinkAsync(place, task.Links ?? [], cancellationToken);
            await attachments.AttachAsync(place, stored, cancellationToken);
        }, cancellationToken);
        return AgentMadeTask.Of(id);
    }

    public async Task<IReadOnlyList<long>> CreateSubtasksAsync(NewAgentSubtasks subtasks, CancellationToken cancellationToken)
    {
        AgentList.RequireWithinLimits(new AgentList(nameof(subtasks.Names), subtasks.Names.Count));
        IReadOnlyList<TaskRow> siblings = await SectionOfAsync(subtasks.ParentId, subtasks.SectionId, cancellationToken);
        AgentPlace place = subtasks.Place ?? new AgentPlace();
        Neighbour? start = place.IsLast ? null : Locate(siblings, place);
        List<long> ids = new();
        await changes.ChangeTogetherAsync(async () =>
        {
            ids.Clear();
            foreach (string name in subtasks.Names)
                ids.Add(await tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = subtasks.ParentId, SectionId = subtasks.SectionId, Name = name }, cancellationToken));

            if (start is null)
                return;

            Neighbour previous = start;
            foreach (long id in ids)
            {
                await tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = id, SectionId = subtasks.SectionId, NeighbourId = previous.Id, IsAfterNeighbour = previous.IsAfter }, cancellationToken);
                previous = new Neighbour(id, true);
            }
        }, cancellationToken);
        return ids;
    }

    public async Task MoveSubtaskAsync(AgentSubtaskMove move, CancellationToken cancellationToken)
    {
        TaskDetail subtask = await tasks.GetTaskAsync(move.SubtaskId, cancellationToken);
        long parentId = subtask.ParentId ?? throw new RefusedException(Refusal.UnknownTask);
        IReadOnlyList<TaskRow> others = (await SectionOfAsync(parentId, move.SectionId, cancellationToken)).Where(row => row.Id != move.SubtaskId).ToList();
        AgentPlace place = move.Place ?? new AgentPlace();
        Neighbour? neighbour = place.IsLast ? others.Count == 0 ? null : new Neighbour(others[^1].Id, true) : Locate(others, place);
        await tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = move.SubtaskId, SectionId = move.SectionId, NeighbourId = neighbour?.Id, IsAfterNeighbour = neighbour?.IsAfter ?? false }, cancellationToken);
    }

    /// <remarks>Assigns a task that is with nobody before it changes its Milestone mark, and any other after.</remarks>
    public async Task UpdateTaskAsync(AgentTaskUpdate update, CancellationToken cancellationToken)
    {
        bool isForSeveral = AgentList.HasSeveralTasks(update.TaskId, update.TaskIds);
        int maxChanges = isForSeveral ? AgentTaskUpdate.MAX_CHANGES_OF_SEVERAL : AgentList.MAX_ENTRIES;
        AgentList.RequireWithinLimits(
            new AgentList(nameof(update.AddTags), update.AddTags?.Count) { Max = maxChanges },
            new AgentList(nameof(update.RemoveTags), update.RemoveTags?.Count) { Max = maxChanges },
            new AgentList(nameof(update.Fields), update.Fields?.Count) { Max = maxChanges },
            new AgentList(nameof(update.AddRelatedTaskIds), update.AddRelatedTaskIds?.Count) { Max = RelatedTask.MAX_PER_TASK },
            new AgentList(nameof(update.RemoveRelatedLinkIds), update.RemoveRelatedLinkIds?.Count) { Max = RelatedTask.MAX_PER_TASK },
            WeekdaysOf(update.Repeat));
        if (isForSeveral)
        {
            await listUpdate.UpdateAsync(update, cancellationToken);
            return;
        }

        TaskDetail task = await tasks.GetTaskAsync(update.TaskId!.Value, cancellationToken);
        if (update.TeamId is { } teamId && teamId != task.AssigneeTeam?.Id)
            throw new RefusedException(Refusal.AgentHandOffNotAllowed);

        AssignTaskForm? assign = await AssignmentOfAsync(task, update, cancellationToken);
        MoveTaskForm? move = HomeMoveOf(task, update);
        List<SetFieldValueForm> values = (update.Fields ?? []).Select(change => ValueOf(task, change)).ToList();
        bool isAssignedFirst = task.Assignee is null;
        await changes.ChangeTogetherAsync(async () =>
        {
            if (assign is not null && isAssignedFirst)
                await tasks.AssignTaskAsync(assign, cancellationToken);

            if (update.IsMilestone is { } isMilestone)
                await tasks.SetMilestoneAsync(new MilestoneForm { TaskId = task.Id, IsMilestone = isMilestone }, cancellationToken);

            if (update.Name is not null)
                await tasks.RenameTaskAsync(new TaskRenameForm { TaskId = task.Id, Name = update.Name }, cancellationToken);

            if (update.Description is { } description)
                await tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = task.Id, Description = description }, cancellationToken);

            if (assign is not null && !isAssignedFirst)
                await tasks.AssignTaskAsync(assign, cancellationToken);

            if (move is not null)
                await homes.MoveTaskAsync(move, cancellationToken);

            if (update.Repeat is { } repeat)
                await tasks.ChangeRepeatAsync(repeat.ToForm(task.Id), cancellationToken);

            await ChangeTagsAsync(task, update, cancellationToken);
            await ChangeRelatedAsync(task.Id, update, cancellationToken);
            foreach (SetFieldValueForm value in values)
                await fields.SetFieldValueAsync(value, cancellationToken);
        }, cancellationToken);
    }

    public Task UpdateProjectAsync(AgentProjectUpdate update, CancellationToken cancellationToken) =>
        changes.ChangeTogetherAsync(async () =>
        {
            if (update.Description is { } description)
                await overviews.DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = update.ProjectId, Description = description }, cancellationToken);

            if (update.OwnerId is { } ownerId)
                await projects.SetOwnerAsync(new ProjectOwnerForm { ProjectId = update.ProjectId, PersonId = ownerId.UnlessNone() }, cancellationToken);

            if (update.Start is not null || update.TargetFinish is not null)
                await projects.SetDatesAsync(new ProjectDatesForm { ProjectId = update.ProjectId, Start = update.Start, TargetFinish = update.TargetFinish }, cancellationToken);
        }, cancellationToken);

    public Task SetProjectCompletedAsync(ProjectCompletionForm form, CancellationToken cancellationToken) => projects.SetCompletedAsync(form, cancellationToken);

    public Task<long> PostStatusUpdateAsync(NewStatusUpdateForm form, CancellationToken cancellationToken) => statusUpdates.PostAsync(form, cancellationToken);

    /// <remarks>One decision, so no one else changes the update between reading the parts the agent left out and saving.</remarks>
    public async Task EditStatusUpdateAsync(AgentStatusUpdateEdit edit, CancellationToken cancellationToken)
    {
        long projectId = (await statusUpdates.GetStatusUpdateAsync(edit.StatusUpdateId, cancellationToken)).ProjectId;
        await changes.ChangeProjectAsync(projectId, async () =>
        {
            StatusUpdateView current = await statusUpdates.GetStatusUpdateAsync(edit.StatusUpdateId, cancellationToken);
            await statusUpdates.EditAsync(new StatusUpdateEditForm
            {
                StatusUpdateId = edit.StatusUpdateId,
                Value = edit.Value ?? current.Summary.Value,
                Title = edit.Title ?? current.Summary.Title,
                CurrentProgress = edit.CurrentProgress ?? current.CurrentProgress,
                NextSteps = edit.NextSteps ?? current.NextSteps,
                Previous = StatusUpdateContent<StatusUpdateValue>.Of(current),
            }, cancellationToken);
        }, cancellationToken);
    }

    public Task DeleteStatusUpdateAsync(long statusUpdateId, CancellationToken cancellationToken) => statusUpdates.DeleteAsync(statusUpdateId, cancellationToken);

    public async Task<AgentDatesResult> ChangeDatesAsync(AgentDatesChange change, CancellationToken cancellationToken) =>
        AgentList.HasSeveralTasks(change.TaskId, change.TaskIds)
            ? AgentDatesResult.From(await selections.ChangeDatesAsync(SelectionDatesForm.From(change), cancellationToken))
            : AgentDatesResult.From(await dates.ChangeDatesAsync(ChangeDatesForm.From(change.TaskId!.Value, change), cancellationToken));

    public Task UndoDateChangeAsync(Guid undoToken, CancellationToken cancellationToken) => dates.UndoDateChangeAsync(undoToken, cancellationToken);

    public async Task<DateChangeResult> ChangeDependenciesAsync(AgentDependencyChange change, CancellationToken cancellationToken)
    {
        AgentList.RequireWithinLimits(
            new AgentList(nameof(change.Add), change.Add?.Count) { Max = Dependency.MAX_PER_TASK },
            new AgentList(nameof(change.Remove), change.Remove?.Count) { Max = Dependency.MAX_PER_TASK });
        IReadOnlyList<DependencyForm> removals = FormsOf(change.TaskId, change.Remove);
        IReadOnlyList<DependencyForm> additions = FormsOf(change.TaskId, change.Add);
        long[] taskIds = removals.Concat(additions).Select(form => form.OtherTaskId!.Value).Append(change.TaskId).Distinct().ToArray();
        await access.RequireReadAllAsync(taskIds, cancellationToken);
        DateChangeResult result = DateChangeResult.NONE;
        await shifts.ChangeWithDependentsAsync(new ShiftRoots(taskIds, () => Task.FromResult(additions.Count > 0)), async downstream =>
        {
            await dependencyEdits.RemoveAsync(removals, cancellationToken);
            await changes.SaveSoFarAsync(cancellationToken);
            IReadOnlyList<Dependency> links = await dependencyEdits.SetAsync(additions, cancellationToken);
            await changes.SaveSoFarAsync(cancellationToken);

            ShiftCause cause = new(shifts.IssueTicket(isNoticeHeld: false), downstream) { Links = links };
            result = (await shifts.ShiftAsync(cause, cancellationToken)).ToResult(cause.Ticket);
            await dependencyEdits.TellWaitingAsync(links, cause.Ticket?.Token, cancellationToken);
        }, cancellationToken);
        return result;
    }

    public async Task<AgentCompletionResult> SetCompletedAsync(AgentCompletion completion, CancellationToken cancellationToken)
    {
        WorkStatus status = completion.IsCompleted ? WorkStatus.Done : WorkStatus.ToDo;
        bool isForSeveral = AgentList.HasSeveralTasks(completion.TaskId, completion.TaskIds);
        AgentCompletionResult result = AgentCompletionResult.NOTHING_MISSING;
        await changes.ChangeTogetherAsync(async () =>
        {
            if (isForSeveral)
                await selections.SetStatusAsync(new SelectionStatusForm { TaskIds = [.. completion.TaskIds!], Status = status }, cancellationToken);
            else
                await tasks.SetStatusAsync(new TaskStatusForm { TaskId = completion.TaskId!.Value, Status = status }, cancellationToken);

            if (completion.IsCompleted)
                result = AgentCompletionResult.From(await expected.ReadMissingAsync(isForSeveral ? completion.TaskIds! : [completion.TaskId!.Value], cancellationToken));
        }, cancellationToken);
        return result;
    }

    public async Task<long> AddCommentAsync(NewAgentComment comment, CancellationToken cancellationToken)
    {
        AgentList.RequireWithinLimits(new AgentList(nameof(comment.Files), comment.Files?.Count), new AgentList(nameof(comment.Links), comment.Links?.Count),
            new AgentList(COMMENT_ATTACHMENTS, (comment.Files?.Count ?? 0) + (comment.Links?.Count ?? 0)) { Max = Comment.MAX_ATTACHMENTS });
        if (comment.StatusUpdateId is { } statusUpdateId)
        {
            if (comment.TaskId is not null || comment.Files is { Count: > 0 } || comment.Links is { Count: > 0 })
                throw new RefusedException(Refusal.InvalidCommentPlace);

            return await statusUpdateComments.AddCommentAsync(new NewStatusUpdateCommentForm { StatusUpdateId = statusUpdateId, Body = comment.Body ?? string.Empty }, cancellationToken);
        }

        long taskId = comment.TaskId ?? throw new RefusedException(Refusal.InvalidCommentPlace);
        IReadOnlyList<FileIntake> files = await attachments.DecodeAsync(comment.Files ?? [], cancellationToken);
        AttachmentPlace place = new() { TaskId = taskId, IsForComment = true };
        RefusalRules.Enforce(FormOf(files.Select(_ => IAgentAttachments.NOT_STORED_ID)));
        await attachments.RequireAsync(place, [], cancellationToken);
        long id = 0;
        await attachments.ChangeWithFilesAsync(files, async stored =>
            id = await comments.AddCommentAsync(FormOf(await attachments.AttachAsync(place, stored, cancellationToken)), cancellationToken), cancellationToken);
        return id;

        NewCommentForm FormOf(IEnumerable<long> attachmentIds) => new()
        {
            TaskId = taskId,
            Body = comment.Body ?? string.Empty,
            Links = attachments.LinkFormsOf(new AttachmentPlace { TaskId = taskId }, comment.Links ?? []).ToList(),
            AttachmentIds = attachmentIds.ToList(),
        };
    }

    public Task UpdatePortfolioAsync(PortfolioItemsForm items, IReadOnlyList<AgentPortfolioFieldChange> fieldValues, CancellationToken cancellationToken)
    {
        AgentList.RequireWithinLimits(
            new AgentList(nameof(items.AddedProjectIds), items.AddedProjectIds.Count),
            new AgentList(nameof(items.RemovedProjectIds), items.RemovedProjectIds.Count),
            new AgentList(nameof(items.AddedPortfolioIds), items.AddedPortfolioIds.Count),
            new AgentList(nameof(items.RemovedPortfolioIds), items.RemovedPortfolioIds.Count),
            new AgentList(nameof(fieldValues), fieldValues.Count));
        return changes.ChangeTogetherAsync(async () =>
        {
            await portfolios.ChangeItemsAsync(items, cancellationToken);
            if (fieldValues.Count == 0)
                return;

            IReadOnlyList<PortfolioFieldSummary> listed = await portfolioFieldReader.ReadAsync(items.PortfolioId, cancellationToken);
            foreach (AgentPortfolioFieldChange change in fieldValues)
            {
                PortfolioFieldSummary field = listed.FirstOrDefault(candidate => candidate.Id == change.FieldId) ?? throw new RefusedException(Refusal.UnknownField);
                PortfolioFieldValueForm form = change.AnswerFor<PortfolioFieldValueForm>(field);
                form.ItemId = change.ItemId;
                await portfolioFields.SetValueAsync(form, cancellationToken);
            }
        }, cancellationToken);
    }

    public async Task AddAttachmentsAsync(NewAgentAttachments added, CancellationToken cancellationToken)
    {
        AgentList.RequireWithinLimits(new AgentList(nameof(added.Files), added.Files?.Count), new AgentList(nameof(added.Links), added.Links?.Count));
        if ((added.Files?.Count ?? 0) + (added.Links?.Count ?? 0) == 0)
            throw new RefusedException(Refusal.InvalidAgentFile);

        AttachmentPlace place = new() { TaskId = added.TaskId, DeliverableId = added.DeliverableId, Round = added.Round };
        IReadOnlyList<FileIntake> files = await attachments.DecodeAsync(added.Files ?? [], cancellationToken);
        await attachments.RequireAsync(place, added.Links ?? [], cancellationToken);
        await attachments.ChangeWithFilesAsync(files, async stored =>
        {
            await attachments.LinkAsync(place, added.Links ?? [], cancellationToken);
            await attachments.AttachAsync(place, stored, cancellationToken);
        }, cancellationToken);
    }

    private async Task<AgentMadeTask> CreateFromTemplateAsync(NewAgentTask task, long templateId, CancellationToken cancellationToken)
    {
        if (task.HasPartOfTemplate)
            throw new RefusedException(Refusal.AgentPartNotWithTemplate);

        if (await templateAccess.FindProjectIdAsync(templateId, cancellationToken) != task.ProjectId)
            throw new RefusedException(Refusal.UnknownTaskTemplate);

        TaskFromTemplate made = await templates.CreateTaskAsync(new TaskFromTemplateForm { TemplateId = templateId, Name = task.Name, SectionId = task.SectionId }, cancellationToken);
        return AgentMadeTask.From(made);
    }

    private async Task SetDueDateAndRepeatAsync(long id, NewAgentTask task, CancellationToken cancellationToken)
    {
        if (task.DueDate is { } due)
            await dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(id, due), cancellationToken);

        if (task.Repeat?.Kind is not null)
            await tasks.ChangeRepeatAsync(task.Repeat.ToForm(id), cancellationToken);
    }

    private static AgentList WeekdaysOf(AgentRepeat? repeat) => new(nameof(AgentRepeat.Weekdays), repeat?.Weekdays?.Count);

    /// <summary>The checked forms of <paramref name="links" /> on the task <paramref name="taskId" />, each link once, as it was last named.</summary>
    private static List<DependencyForm> FormsOf(long taskId, IReadOnlyList<AgentDependencyLink>? links)
    {
        List<DependencyForm> forms = (links ?? []).GroupBy(link => (link.OtherTaskId, link.Direction)).Select(named => named.Last().FormFor(taskId)).ToList();
        forms.ForEach(RefusalRules.Enforce);
        return forms;
    }

    /// <summary>The subtask <paramref name="place" /> puts a subtask next to, null when it goes first among none; <paramref name="place" /> is not last.</summary>
    private static Neighbour? Locate(IReadOnlyList<TaskRow> others, AgentPlace place) => place.AfterSubtaskId is { } after
        ? others.Any(row => row.Id == after) ? new Neighbour(after, true) : throw new RefusedException(Refusal.NeighbourNotInSection)
        : others.Count == 0 ? null : new Neighbour(others[0].Id, false);

    private static MoveTaskForm? HomeMoveOf(TaskDetail task, AgentTaskUpdate update)
    {
        if (update.SectionId is not { } sectionId)
            return null;

        long projectId = update.ProjectId ?? (task.Homes.Count == 1 ? task.Homes[0].ProjectId : throw new RefusedException(Refusal.TaskNotInProject));
        return new MoveTaskForm { TaskId = task.Id, ProjectId = projectId, SectionId = sectionId.UnlessNone() };
    }

    private static SetFieldValueForm ValueOf(TaskDetail task, AgentTaskFieldChange change)
    {
        TaskFieldView field = task.Fields.FirstOrDefault(candidate => candidate.FieldId == change.FieldId) ?? throw new RefusedException(Refusal.FieldNotOnTask);
        SetFieldValueForm form = change.AnswerFor<SetFieldValueForm>(field);
        form.TaskId = task.Id;
        return form;
    }

    private async Task<AssignTaskForm?> AssignmentOfAsync(TaskDetail task, AgentTaskUpdate update, CancellationToken cancellationToken)
    {
        if (update.AssigneeId is not { } personId || task.Assignee?.Id == personId)
        {
            AgentDueDate.Require(isTakenFromIntake: false, update.DueDate);
            return null;
        }

        if (!task.CanAssign)
            throw new RefusedException(Refusal.AssignmentNotAllowed);

        IReadOnlyList<PersonSummary> assignable = await tasks.GetAssignableAsync(task.Id, cancellationToken);
        return assignable.Any(person => person.Id == personId) ? new AssignTaskForm { TaskId = task.Id, PersonId = personId, DueDate = update.DueDate } : throw new RefusedException(Refusal.AssigneeNotInTeam);
    }

    private async Task<IReadOnlyList<TaskRow>> SectionOfAsync(long parentId, long? sectionId, CancellationToken cancellationToken)
    {
        TaskDetail parent = await tasks.GetTaskAsync(parentId, cancellationToken);
        return parent.SubtaskSections.FirstOrDefault(section => section.Id == sectionId)?.Tasks
               ?? (sectionId is null ? [] : throw new RefusedException(Refusal.UnknownSection));
    }

    private async Task ChangeTagsAsync(TaskDetail task, AgentTaskUpdate update, CancellationToken cancellationToken)
    {
        foreach (string name in update.RemoveTags ?? [])
        {
            if (task.Tags.FirstOrDefault(tag => tag.Name.IsSameName(name)) is { } present)
                await tags.RemoveTagAsync(new RemoveTagForm { TaskId = task.Id, TagId = present.Id }, cancellationToken);
        }

        if (update.AddTags is not { Count: > 0 } added)
            return;

        TaskTagChoices choices = await tags.GetTaskTagChoicesAsync(new TaskTagQuery { TaskId = task.Id }, cancellationToken);
        foreach (string name in added)
        {
            if (choices.Offered.FirstOrDefault(tag => tag.Name.IsSameName(name)) is { } offered)
                await tags.AddTagAsync(new AddTagForm { TaskId = task.Id, TagId = offered.Id }, cancellationToken);
            else if (choices.NewTagProject is { } project)
                await tags.AddNewTagAsync(new NewTaskTagForm { TaskId = task.Id, OpenedFromProjectId = project.Id, Name = name }, cancellationToken);
            else
                throw new RefusedException(Refusal.UnknownTag);
        }
    }

    private async Task ChangeRelatedAsync(long taskId, AgentTaskUpdate update, CancellationToken cancellationToken)
    {
        foreach (long linkId in update.RemoveRelatedLinkIds ?? [])
            await related.UnrelateAsync(new UnrelateTaskForm { TaskId = taskId, LinkId = linkId }, cancellationToken);

        foreach (long relatedId in update.AddRelatedTaskIds ?? [])
            await related.RelateAsync(new RelateTaskForm { TaskId = taskId, RelatedId = relatedId }, cancellationToken);
    }

    private sealed record Neighbour(long Id, bool IsAfter);
}
