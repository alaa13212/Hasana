using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskService(HasanaDbContext db, ITaskAccess tasks, ITaskFacets facets, IActivityLog activity, INoticeProducer notices, ICurrentSession session, IProjectAccess access, IAssignmentGate assignments, IRichText richText, TimeProvider clock) : ITaskService
{
    public async Task<TaskDetail> GetTaskAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        await db.Entry(task).Reference(item => item.Assignee).LoadAsync(cancellationToken);
        List<TaskRow> subtasks = await db.Tasks.AsNoTracking()
            .Where(subtask => subtask.ParentId == taskId)
            .OrderBy(subtask => subtask.Position)
            .ThenBy(subtask => subtask.Id)
            .Select(subtask => new TaskRow(subtask.Id, subtask.Name, subtask.Status, db.Tasks.Count(child => child.ParentId == subtask.Id),
                subtask.Assignee == null ? null : new PersonSummary(subtask.Assignee.Id, subtask.Assignee.Name, subtask.Assignee.Email)))
            .ToListAsync(cancellationToken);
        IReadOnlyList<PersonSummary> followers = await facets.ReadFollowersAsync(task.Id, cancellationToken);
        IReadOnlyList<TaskHomeView> homes = await facets.ReadHomesAsync(task.ParentId ?? task.Id, cancellationToken);
        return new TaskDetail(task.Id, task.ProjectId, homes.FirstOrDefault(home => home.ProjectId == task.ProjectId)?.ProjectName, task.ParentId, task.Name, task.Description,
            await richText.RenderAsync(task.Description, cancellationToken), task.Status,
            await access.CanWorkAsync(task.Project.TeamId, cancellationToken), subtasks,
            task.Assignee is null ? null : PersonSummary.From(task.Assignee), await assignments.MayAssignAsync(task.Project.TeamId, cancellationToken),
            homes, await facets.ReadFieldsAsync(task.Id, cancellationToken),
            await facets.ReadTagsAsync(task.Id, cancellationToken), followers, followers.Any(follower => follower.Id == session.RequirePersonId()),
            await access.CanWorkOnAnyAsync(cancellationToken));
    }

    public async Task<long> QuickAddAsync(QuickAddForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
        if (form.SectionId is { } sectionId && !await db.Sections.AnyAsync(section => section.Id == sectionId && section.ProjectId == form.ProjectId, cancellationToken))
            throw new RefusedException(Refusal.UnknownSection);

        int position = await TaskPositions.NextInSectionAsync(db.TaskHomes, new SectionKey(form.ProjectId, form.SectionId), cancellationToken);
        TaskItem added = new() { ProjectId = form.ProjectId, Name = form.Name.Trim(), CreatedAt = clock.GetUtcNow() };
        added.Homes.Add(new TaskHome { ProjectId = form.ProjectId, SectionId = form.SectionId, Position = position });
        db.Tasks.Add(added);
        activity.Record(added, new ActivityChange(ActivityKind.Created));
        await db.SaveChangesAsync(cancellationToken);
        return added.Id;
    }

    public async Task<long> AddSubtaskAsync(NewSubtaskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskItem parent = await tasks.FindForChangeAsync(form.ParentId, cancellationToken);
        int position = await TaskPositions.NextSubtaskAsync(db.Tasks, parent.Id, cancellationToken);
        TaskItem added = new() { ProjectId = parent.ProjectId, ParentId = parent.Id, Name = form.Name.Trim(), Position = position, CreatedAt = clock.GetUtcNow() };
        db.Tasks.Add(added);
        activity.Record(added, new ActivityChange(ActivityKind.Created));
        activity.Record(parent, new ActivityChange(ActivityKind.SubtaskAdded, To: added.Name, TargetId: added.Id));
        await db.SaveChangesAsync(cancellationToken);
        return added.Id;
    }

    public async Task EditTaskAsync(TaskEditForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
        string name = form.Name.Trim();
        if (name != task.Name)
            activity.Record(task, new ActivityChange(ActivityKind.Renamed, task.Name, name));

        string previous = task.Description;
        task.Name = name;
        task.Description = form.Description;
        if (task.Description != previous)
        {
            activity.Record(task, new ActivityChange(ActivityKind.DescriptionChanged));
            await notices.ProduceDescriptionMentionsAsync(task, previous, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<string> PreviewDescriptionAsync(string markdown, CancellationToken cancellationToken)
    {
        if (markdown.Length > TaskItem.MAX_DESCRIPTION_LENGTH)
            throw new RefusedException(Refusal.DescriptionTooLong);

        return await richText.RenderAsync(markdown, cancellationToken);
    }

    public async Task SetStatusAsync(TaskStatusForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
        if (form.Status != task.Status)
            activity.Record(task, new ActivityChange(ActivityKind.StatusChanged, task.Status.ToString(), form.Status.ToString()));

        task.SetStatus(form.Status, clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task AssignTaskAsync(AssignTaskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
        long assigneeId = form.PersonId!.Value;
        await assignments.RequireAsync(task.Project.TeamId, assigneeId, cancellationToken);
        if (assigneeId != task.AssigneeId)
        {
            activity.Record(task, new ActivityChange(ActivityKind.Assigned, TargetId: assigneeId));
            await notices.ProduceAssignedAsync(task, assigneeId, cancellationToken);
        }

        task.AssigneeId = assigneeId;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PersonSummary>> GetAssignableAsync(long taskId, CancellationToken cancellationToken) =>
        await assignments.ListAssignableAsync((await tasks.RequireReadAsync(taskId, cancellationToken)).Project.TeamId, cancellationToken);

    public async Task MoveSubtaskAsync(MoveSubtaskForm form, CancellationToken cancellationToken)
    {
        TaskItem subtask = await tasks.FindForChangeAsync(form.SubtaskId, cancellationToken);
        if (subtask.ParentId is not { } parentId)
            throw new RefusedException(Refusal.UnknownTask);

        List<TaskItem> siblings = await db.Tasks.Where(task => task.ParentId == parentId).OrderBy(task => task.Position).ThenBy(task => task.Id).ToListAsync(cancellationToken);
        int from = siblings.IndexOf(subtask);
        int to = Math.Clamp(from + form.Places, 0, siblings.Count - 1);
        if (to != from)
            activity.Record(await tasks.RequireReadAsync(parentId, cancellationToken), new ActivityChange(ActivityKind.SubtaskMoved, To: subtask.Name, TargetId: subtask.Id));

        siblings.Remove(subtask);
        siblings.Insert(to, subtask);
        for (int index = 0; index < siblings.Count; index++)
            siblings[index].Position = index + 1;

        await db.SaveChangesAsync(cancellationToken);
    }
}
