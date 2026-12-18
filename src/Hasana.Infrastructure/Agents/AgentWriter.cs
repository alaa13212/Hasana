using Hasana.Application.Agents;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentWriter(ITaskService tasks, ITaskHomeService homes, ITagService tags, ICustomFieldService fields, ICommentService comments, IAgentAttachments attachments) : IAgentWriter
{
    public async Task<long> CreateTaskAsync(NewAgentTask task, CancellationToken cancellationToken)
    {
        QuickAddForm form = new() { ProjectId = task.ProjectId, SectionId = task.SectionId, Name = task.Name };
        RefusalRules.Enforce(form);
        RefusalRules.Enforce(new TaskDescriptionForm { Description = task.Description ?? string.Empty });
        IReadOnlyList<DecodedFile> files = await attachments.DecodeAsync(task.Files ?? [], cancellationToken);
        attachments.FormsOf(new AttachmentPlace(), task.Links ?? []);

        long id = await tasks.QuickAddAsync(form, cancellationToken);
        if (!string.IsNullOrWhiteSpace(task.Description))
            await tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = id, Description = task.Description }, cancellationToken);

        if (task.RequestToTeamId is { } teamId)
            await tasks.AssignTaskAsync(new AssignTaskForm { TaskId = id, TeamId = teamId }, cancellationToken);

        AttachmentPlace place = new() { TaskId = id };
        await attachments.StoreAsync(place, files, cancellationToken);
        await attachments.LinkAsync(place, task.Links ?? [], cancellationToken);
        return id;
    }

    public async Task<IReadOnlyList<long>> CreateSubtasksAsync(NewAgentSubtasks subtasks, CancellationToken cancellationToken)
    {
        List<NewSubtaskForm> forms = subtasks.Names.Select(name => new NewSubtaskForm { ParentId = subtasks.ParentId, SectionId = subtasks.SectionId, Name = name }).ToList();
        forms.ForEach(RefusalRules.Enforce);
        IReadOnlyList<TaskRow> siblings = await SectionOfAsync(subtasks.ParentId, subtasks.SectionId, cancellationToken);
        Neighbour? start = StartOf(siblings, subtasks);

        List<long> ids = new();
        foreach (NewSubtaskForm form in forms)
            ids.Add(await tasks.AddSubtaskAsync(form, cancellationToken));

        if (start is null)
            return ids;

        Neighbour previous = start;
        foreach (long id in ids)
        {
            await tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = id, SectionId = subtasks.SectionId, NeighbourId = previous.Id, IsAfterNeighbour = previous.IsAfter }, cancellationToken);
            previous = new Neighbour(id, true);
        }

        return ids;
    }

    public async Task MoveSubtaskAsync(AgentSubtaskMove move, CancellationToken cancellationToken)
    {
        TaskDetail subtask = await tasks.GetTaskAsync(move.SubtaskId, cancellationToken);
        long parentId = subtask.ParentId ?? throw new RefusedException(Refusal.UnknownTask);
        IReadOnlyList<TaskRow> others = (await SectionOfAsync(parentId, move.SectionId, cancellationToken)).Where(row => row.Id != move.SubtaskId).ToList();
        Neighbour? neighbour = move switch
        {
            { AfterSubtaskId: { } after } => others.Any(row => row.Id == after) ? new Neighbour(after, true) : throw new RefusedException(Refusal.NeighbourNotInSection),
            { IsAtStart: true } => others.Count == 0 ? null : new Neighbour(others[0].Id, false),
            _ => others.Count == 0 ? null : new Neighbour(others[^1].Id, true),
        };
        await tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = move.SubtaskId, SectionId = move.SectionId, NeighbourId = neighbour?.Id, IsAfterNeighbour = neighbour?.IsAfter ?? false }, cancellationToken);
    }

    public async Task UpdateTaskAsync(AgentTaskUpdate update, CancellationToken cancellationToken)
    {
        TaskDetail task = await tasks.GetTaskAsync(update.TaskId, cancellationToken);
        TaskDescriptionForm? description = DescriptionOf(update);
        TaskRenameForm? rename = update.Name is null ? null : new TaskRenameForm { TaskId = task.Id, Name = update.Name };
        if (description is not null)
            RefusalRules.Enforce(description);

        if (rename is not null)
            RefusalRules.Enforce(rename);

        AssignTaskForm? assign = await AssignmentOfAsync(task, update, cancellationToken);
        MoveTaskForm? move = HomeMoveOf(task, update);
        List<SetFieldValueForm> values = (update.Fields ?? []).Select(change => ValueOf(task, change)).ToList();

        if (rename is not null)
            await tasks.RenameTaskAsync(rename, cancellationToken);

        if (description is not null)
            await tasks.DescribeTaskAsync(description, cancellationToken);

        if (assign is not null)
            await tasks.AssignTaskAsync(assign, cancellationToken);

        if (move is not null)
            await homes.MoveTaskAsync(move, cancellationToken);

        await ChangeTagsAsync(task, update, cancellationToken);
        foreach (SetFieldValueForm value in values)
            await fields.SetFieldValueAsync(value, cancellationToken);
    }

    public async Task<long> AddCommentAsync(NewAgentComment comment, CancellationToken cancellationToken)
    {
        AttachmentPlace place = new() { TaskId = comment.TaskId };
        NewCommentForm form = new() { TaskId = comment.TaskId, Body = comment.Body ?? string.Empty, Links = attachments.FormsOf(place, comment.Links ?? []).ToList() };
        IReadOnlyList<DecodedFile> files = await attachments.DecodeAsync(comment.Files ?? [], cancellationToken);
        RefusalRules.Enforce(new NewCommentForm { TaskId = form.TaskId, Body = form.Body, Links = form.Links, AttachmentIds = files.Select(_ => 0L).ToList() });
        form.AttachmentIds = (await attachments.StoreAsync(new AttachmentPlace { TaskId = comment.TaskId, IsForComment = true }, files, cancellationToken)).ToList();
        return await comments.AddCommentAsync(form, cancellationToken);
    }

    public async Task AddAttachmentsAsync(NewAgentAttachments added, CancellationToken cancellationToken)
    {
        if ((added.Files?.Count ?? 0) + (added.Links?.Count ?? 0) == 0)
            throw new RefusedException(Refusal.InvalidAgentFile);

        AttachmentPlace place = new() { TaskId = added.TaskId, DeliverableId = added.DeliverableId, Round = added.Round };
        attachments.FormsOf(place, added.Links ?? []);
        await attachments.StoreAsync(place, await attachments.DecodeAsync(added.Files ?? [], cancellationToken), cancellationToken);
        await attachments.LinkAsync(place, added.Links ?? [], cancellationToken);
    }

    private static TaskDescriptionForm? DescriptionOf(AgentTaskUpdate update) => update.Description is null
        ? null
        : new TaskDescriptionForm
        {
            TaskId = update.TaskId,
            Description = update.Description,
            PreviousDescription = update.DescriptionVersion ?? throw new RefusedException(Refusal.DescriptionChanged),
        };

    private static Neighbour? StartOf(IReadOnlyList<TaskRow> siblings, NewAgentSubtasks subtasks) => subtasks switch
    {
        { AfterSubtaskId: { } after } => siblings.Any(row => row.Id == after) ? new Neighbour(after, true) : throw new RefusedException(Refusal.NeighbourNotInSection),
        { IsAtStart: true } => siblings.Count == 0 ? null : new Neighbour(siblings[0].Id, false),
        _ => null,
    };

    private static MoveTaskForm? HomeMoveOf(TaskDetail task, AgentTaskUpdate update)
    {
        if (update.SectionId is not { } sectionId)
            return null;

        long projectId = update.ProjectId ?? (task.Homes.Count == 1 ? task.Homes[0].ProjectId : throw new RefusedException(Refusal.TaskNotInProject));
        return new MoveTaskForm { TaskId = task.Id, ProjectId = projectId, SectionId = sectionId == 0 ? null : sectionId };
    }

    private static SetFieldValueForm ValueOf(TaskDetail task, AgentFieldChange change)
    {
        TaskFieldView field = task.Fields.FirstOrDefault(candidate => candidate.FieldId == change.FieldId) ?? throw new RefusedException(Refusal.FieldNotOnTask);
        CustomFieldOptionSummary? option = change.Option is null ? null : field.Options.FirstOrDefault(candidate => string.Equals(candidate.Name, change.Option, StringComparison.CurrentCultureIgnoreCase));
        if (change.Option is not null && option is null)
            throw new RefusedException(Refusal.InvalidFieldValue);

        return new SetFieldValueForm { TaskId = task.Id, FieldId = field.FieldId, Text = change.Text ?? string.Empty, Number = change.Number, OptionId = option?.Id };
    }

    private async Task<AssignTaskForm?> AssignmentOfAsync(TaskDetail task, AgentTaskUpdate update, CancellationToken cancellationToken)
    {
        if (update.AssigneeId is not { } personId || task.Assignee?.Id == personId)
            return null;

        if (!task.CanAssign)
            throw new RefusedException(Refusal.AssignmentNotAllowed);

        IReadOnlyList<PersonSummary> assignable = await tasks.GetAssignableAsync(task.Id, cancellationToken);
        return assignable.Any(person => person.Id == personId) ? new AssignTaskForm { TaskId = task.Id, PersonId = personId } : throw new RefusedException(Refusal.AssigneeNotInTeam);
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
            if (task.Tags.FirstOrDefault(tag => Same(tag.Name, name)) is { } present)
                await tags.RemoveTagAsync(new RemoveTagForm { TaskId = task.Id, TagId = present.Id }, cancellationToken);
        }

        if (update.AddTags is not { Count: > 0 } added)
            return;

        TaskTagChoices choices = await tags.GetTaskTagChoicesAsync(new TaskTagQuery { TaskId = task.Id }, cancellationToken);
        foreach (string name in added)
        {
            if (choices.Offered.FirstOrDefault(tag => Same(tag.Name, name)) is { } offered)
                await tags.AddTagAsync(new AddTagForm { TaskId = task.Id, TagId = offered.Id }, cancellationToken);
            else
                await tags.AddNewTagAsync(new NewTaskTagForm { TaskId = task.Id, Name = name }, cancellationToken);
        }
    }

    private static bool Same(string first, string second) => string.Equals(first.Trim(), second.Trim(), StringComparison.CurrentCultureIgnoreCase);

    private sealed record Neighbour(long Id, bool IsAfter);
}
