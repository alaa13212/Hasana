using Hasana.Application.Deletion;
using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.LiveUpdates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace Hasana.Infrastructure.Deletion;

internal sealed class Restores(HasanaDbContext db, IWorkChanges changes, IActivityLog activity, ILiveReach reach) : IRestores
{
    public async Task RestoreAsync(DeletedItemForm form, CancellationToken cancellationToken)
    {
        switch (form.Kind)
        {
            case DeletedKind.Task:
                await RestoreTaskAsync(form.Id, cancellationToken);
                break;
            case DeletedKind.Project:
                await RestoreProjectAsync(form.Id, cancellationToken);
                break;
            case DeletedKind.Attachment:
                await RestoreAttachmentAsync(form.Id, cancellationToken);
                break;
            default:
                await RestoreCommentAsync(form.Id, cancellationToken);
                break;
        }
    }

    private async Task RestoreTaskAsync(long taskId, CancellationToken cancellationToken)
    {
        long[] held = await db.Tasks.IgnoreQueryFilters().Where(task => task.Id == taskId || task.DeletedWithTaskId == taskId).Select(task => task.Id).ToArrayAsync(cancellationToken);
        if (held.Length == 0)
            throw new RefusedException(Refusal.UnknownDeletedItem);

        await changes.ChangeTasksAsync(held, async () =>
        {
            TaskItem task = await db.Tasks.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.Id == taskId && item.DeletedAt != null
                                                                                             && item.DeletedWithTaskId == null && item.DeletedWithProjectId == null, cancellationToken)
                            ?? throw new RefusedException(Refusal.UnknownDeletedItem);
            if (await IsTaskWithinDeletedAsync(task, cancellationToken))
                throw new RefusedException(Refusal.DeletedWithin);

            task.Restore();
            IQueryable<TaskItem> subtasks = db.Tasks.IgnoreQueryFilters().Where(item => item.DeletedWithTaskId == taskId);
            await changes.UpdateInBulkAsync(new BulkUpdate<TaskItem>(subtasks, setters => ClearTaskDeletion(setters), await reach.ReachOfTasksAsync(db, new TaskReach(task.ProjectId, [.. held]), cancellationToken)), cancellationToken);
            activity.Record(task, new ActivityChange(ActivityKind.TaskRestored));
            if (task.ParentId is { } parentId)
            {
                TaskItem parent = await db.Tasks.SingleAsync(item => item.Id == parentId, cancellationToken);
                activity.Record(parent, new ActivityChange(ActivityKind.SubtaskRestored, To: task.Name, TargetId: task.Id));
            }
        }, cancellationToken);
    }

    private async Task RestoreProjectAsync(long projectId, CancellationToken cancellationToken)
    {
        if (!await db.Projects.IgnoreQueryFilters().AnyAsync(project => project.Id == projectId && project.DeletedAt != null, cancellationToken))
            throw new RefusedException(Refusal.UnknownDeletedItem);

        await changes.ChangeProjectsAsync([projectId], async () =>
        {
            if (!await db.Projects.IgnoreQueryFilters().AnyAsync(project => project.Id == projectId && project.DeletedAt != null, cancellationToken))
                throw new RefusedException(Refusal.UnknownDeletedItem);

            IQueryable<TaskItem> taken = db.Tasks.IgnoreQueryFilters().Where(task => task.DeletedWithProjectId == projectId);
            long[] takenIds = await taken.Select(task => task.Id).ToArrayAsync(cancellationToken);
            await changes.UpdateInBulkAsync(new BulkUpdate<TaskItem>(taken, setters => ClearTaskDeletion(setters), await reach.ReachOfTasksAsync(db, new TaskReach(projectId, takenIds), cancellationToken)), cancellationToken);
            IQueryable<TaskHome> handedOver = db.TaskHomes.IgnoreQueryFilters().Where(home => home.ProjectId == projectId && home.DidOwnTaskWhenProjectDeleted);
            long[] handedOverIds = await handedOver.Select(home => home.TaskId).ToArrayAsync(cancellationToken);
            IQueryable<TaskItem> again = db.Tasks.IgnoreQueryFilters().Where(task => handedOverIds.Contains(task.Id) || task.Ancestors.Any(above => handedOverIds.Contains(above.AncestorId)));
            long[] againIds = await again.Select(task => task.Id).ToArrayAsync(cancellationToken);
            await changes.UpdateInBulkAsync(new BulkUpdate<TaskItem>(again, setters => setters.SetProperty(task => task.ProjectId, projectId),
                await reach.ReachOfTasksAsync(db, new TaskReach(projectId, againIds), cancellationToken)), cancellationToken);
            await changes.UpdateInBulkAsync(new BulkUpdate<TaskHome>(handedOver, setters => setters.SetProperty(home => home.DidOwnTaskWhenProjectDeleted, false), []), cancellationToken);
            await changes.UpdateInBulkAsync(new BulkUpdate<Project>(db.Projects.IgnoreQueryFilters().Where(project => project.Id == projectId),
                setters => setters.SetProperty(project => project.DeletedAt, (DateTimeOffset?)null).SetProperty(project => project.DeletedById, (long?)null), reach.ProjectAccess(projectId)), cancellationToken);
        }, cancellationToken);
    }

    private async Task RestoreAttachmentAsync(long attachmentId, CancellationToken cancellationToken)
    {
        long taskId = await db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.Id == attachmentId && attachment.DeletedAt != null)
                          .Select(attachment => (long?)attachment.TaskId).SingleOrDefaultAsync(cancellationToken)
                      ?? throw new RefusedException(Refusal.UnknownDeletedItem);
        await changes.ChangeTasksAsync([taskId], async () =>
        {
            Attachment attachment = await db.Attachments.IgnoreQueryFilters().Include(item => item.Comment).SingleOrDefaultAsync(item => item.Id == attachmentId && item.DeletedAt != null, cancellationToken)
                                    ?? throw new RefusedException(Refusal.UnknownDeletedItem);
            TaskItem task = await FindLiveTaskAsync(taskId, cancellationToken);
            if (attachment.Comment is { IsDeleted: true })
                throw new RefusedException(Refusal.DeletedWithin);

            attachment.Restore();
            if (attachment.CommentId is null)
                activity.Record(task, new ActivityChange(attachment.ReviewRoundId is null && attachment.DecisionRoundId is null ? ActivityKind.AttachmentAdded : ActivityKind.ReviewAttachmentAdded, To: attachment.Name));
        }, cancellationToken);
    }

    private async Task RestoreCommentAsync(long commentId, CancellationToken cancellationToken)
    {
        long taskId = await db.Comments.Where(comment => comment.Id == commentId && comment.DeletedAt != null).Select(comment => (long?)comment.TaskId).SingleOrDefaultAsync(cancellationToken)
                      ?? throw new RefusedException(Refusal.UnknownDeletedItem);
        await changes.ChangeTasksAsync([taskId], async () =>
        {
            Comment comment = await db.Comments.SingleOrDefaultAsync(item => item.Id == commentId && item.DeletedAt != null, cancellationToken)
                              ?? throw new RefusedException(Refusal.UnknownDeletedItem);
            await FindLiveTaskAsync(taskId, cancellationToken);
            comment.Restore();
        }, cancellationToken);
    }

    /// <summary>The task, refused with <see cref="Refusal.DeletedWithin" /> while it or its project is deleted.</summary>
    private async Task<TaskItem> FindLiveTaskAsync(long taskId, CancellationToken cancellationToken) =>
        await db.Tasks.SingleOrDefaultAsync(task => task.Id == taskId, cancellationToken) ?? throw new RefusedException(Refusal.DeletedWithin);

    private async Task<bool> IsTaskWithinDeletedAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (await db.Projects.IgnoreQueryFilters().AnyAsync(project => project.Id == task.ProjectId && project.DeletedAt != null, cancellationToken))
            return true;

        return task.ParentId is { } parentId && await db.Tasks.IgnoreQueryFilters().AnyAsync(parent => parent.Id == parentId && parent.DeletedAt != null, cancellationToken);
    }

    private static void ClearTaskDeletion(UpdateSettersBuilder<TaskItem> setters) =>
        setters.SetProperty(task => task.DeletedAt, (DateTimeOffset?)null).SetProperty(task => task.DeletedById, (long?)null)
            .SetProperty(task => task.DeletedWithTaskId, (long?)null).SetProperty(task => task.DeletedWithProjectId, (long?)null);
}
