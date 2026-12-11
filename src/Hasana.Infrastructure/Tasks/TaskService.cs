using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskService(HasanaDbContext db, ITaskAccess tasks, ITaskFacets facets, IActivityLog activity, ICurrentSession session, IProjectAccess access, IAssignmentGate assignments, IRichText richText, IVisibility visibility, TimeProvider clock) : ITaskService
{
    public async Task<TaskDetail> GetTaskAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        await db.Entry(task).Reference(item => item.Assignee).LoadAsync(cancellationToken);
        List<TaskRow> subtasks = await db.Tasks.AsNoTracking()
            .Where(subtask => subtask.ParentId == taskId)
            .OrderBy(subtask => subtask.Position)
            .ThenBy(subtask => subtask.Id)
            .Select(subtask => new TaskRow(subtask.Id, subtask.Name, subtask.Status, db.Tasks.Count(child => child.ParentId == subtask.Id)))
            .ToListAsync(cancellationToken);
        IReadOnlyList<PersonSummary> followers = await facets.ReadFollowersAsync(task.Id, cancellationToken);
        return new TaskDetail(task.Id, task.ProjectId, await ReadOwningProjectNameAsync(task, cancellationToken), task.ParentId, task.Name, task.Description,
            await richText.RenderAsync(task.Description, cancellationToken), task.Status,
            await access.CanWorkAsync(task.Project.TeamId, cancellationToken), subtasks,
            task.Assignee is null ? null : PersonSummary.From(task.Assignee), await assignments.MayAssignAsync(task.Project.TeamId, cancellationToken),
            await facets.ReadHomesAsync(task.ParentId ?? task.Id, cancellationToken), await facets.ReadFieldsAsync(task.Id, cancellationToken),
            await facets.ReadTagsAsync(task.Id, cancellationToken), followers, followers.Any(follower => follower.Id == session.RequirePersonId()),
            await access.CanWorkOnAnyAsync(cancellationToken));
    }

    public async Task<long> QuickAddAsync(QuickAddForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
        if (form.SectionId is { } sectionId && !await db.Sections.AnyAsync(section => section.Id == sectionId && section.ProjectId == form.ProjectId, cancellationToken))
            throw new RefusedException(Refusal.UnknownSection);

        int position = await db.TaskHomes.NextPositionAsync(form.ProjectId, form.SectionId, cancellationToken);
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
        TaskItem parent = await tasks.RequireReadAsync(form.ParentId, cancellationToken);
        await access.RequireWorkAsync(parent.Project.TeamId, cancellationToken);
        int last = await db.Tasks.Where(task => task.ParentId == parent.Id).MaxAsync(task => (int?)task.Position, cancellationToken) ?? 0;
        TaskItem added = new() { ProjectId = parent.ProjectId, ParentId = parent.Id, Name = form.Name.Trim(), Position = last + 1, CreatedAt = clock.GetUtcNow() };
        db.Tasks.Add(added);
        activity.Record(added, new ActivityChange(ActivityKind.Created));
        activity.Record(parent, new ActivityChange(ActivityKind.SubtaskAdded, To: added.Name, TargetId: added.Id));
        await db.SaveChangesAsync(cancellationToken);
        return added.Id;
    }

    public async Task EditTaskAsync(TaskEditForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
        await access.RequireWorkAsync(task.Project.TeamId, cancellationToken);
        string name = form.Name.Trim();
        if (name != task.Name)
            activity.Record(task, new ActivityChange(ActivityKind.Renamed, task.Name, name));

        if (form.Description != task.Description)
            activity.Record(task, new ActivityChange(ActivityKind.DescriptionChanged));

        task.Name = name;
        task.Description = form.Description;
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
        TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
        await access.RequireWorkAsync(task.Project.TeamId, cancellationToken);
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
            activity.Record(task, new ActivityChange(ActivityKind.Assigned, TargetId: assigneeId));

        task.AssigneeId = assigneeId;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PersonSummary>> GetAssignableAsync(long taskId, CancellationToken cancellationToken) =>
        await assignments.ListAssignableAsync((await tasks.RequireReadAsync(taskId, cancellationToken)).Project.TeamId, cancellationToken);

    public async Task FollowTaskAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        long personId = session.RequirePersonId();
        if (await db.TaskFollowers.AnyAsync(follower => follower.TaskId == task.Id && follower.PersonId == personId, cancellationToken))
            return;

        db.TaskFollowers.Add(new TaskFollower { TaskId = task.Id, PersonId = personId });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UnfollowTaskAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        long personId = session.RequirePersonId();
        TaskFollower? following = await db.TaskFollowers.SingleOrDefaultAsync(follower => follower.TaskId == task.Id && follower.PersonId == personId, cancellationToken);
        if (following is null)
            return;

        db.TaskFollowers.Remove(following);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task MoveSubtaskAsync(MoveSubtaskForm form, CancellationToken cancellationToken)
    {
        TaskItem subtask = await tasks.RequireReadAsync(form.SubtaskId, cancellationToken);
        if (subtask.ParentId is not { } parentId)
            throw new RefusedException(Refusal.UnknownTask);

        await access.RequireWorkAsync(subtask.Project.TeamId, cancellationToken);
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

    private async Task<string?> ReadOwningProjectNameAsync(TaskItem task, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.Projects.AsNoTracking().Where(scope.Projects).Where(project => project.Id == task.ProjectId)
            .Select(project => project.Name).SingleOrDefaultAsync(cancellationToken);
    }
}
