using Hasana.Application.Attachments;
using Hasana.Application.Deletion;
using Hasana.Application.Jobs;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Domain.Attachments;
using Hasana.Domain.Deletion;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

internal sealed class Purges(HasanaDbContext db, IWorkChanges changes, IJobQueue jobs, TimeProvider clock) : IPurges
{
    public async Task PurgeAsync(DeletedItemForm form, CancellationToken cancellationToken)
    {
        switch (form.Kind)
        {
            case DeletedKind.Task:
                await PurgeTasksAsync([await RequireRowAsync(db.Tasks.IgnoreQueryFilters().Where(task => task.DeletedAt != null && task.DeletedWithTaskId == null && task.DeletedWithProjectId == null), form.Id, cancellationToken)], cancellationToken);
                break;
            case DeletedKind.Project:
                await PurgeProjectAsync(await RequireRowAsync(db.Projects.IgnoreQueryFilters().Where(project => project.DeletedAt != null), form.Id, cancellationToken), cancellationToken);
                break;
            case DeletedKind.Attachment:
                await PurgeAttachmentAsync(await RequireRowAsync(db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.DeletedAt != null), form.Id, cancellationToken), cancellationToken);
                break;
            default:
                await PurgeCommentAsync(await RequireRowAsync(db.Comments.Where(comment => comment.DeletedAt != null), form.Id, cancellationToken), cancellationToken);
                break;
        }
    }

    public async Task PurgeExpiredAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset cutOff = DeletionRetention.CutOff(clock.GetUtcNow());
        foreach (long projectId in await db.Projects.IgnoreQueryFilters().Where(project => project.DeletedAt <= cutOff).Select(project => project.Id).ToListAsync(cancellationToken))
            await PurgeProjectAsync(projectId, cancellationToken);

        long[] taskIds = await db.Tasks.IgnoreQueryFilters().Where(task => task.DeletedAt <= cutOff).Select(task => task.Id).ToArrayAsync(cancellationToken);
        if (taskIds.Length > 0)
            await PurgeTasksAsync(taskIds, cancellationToken);

        foreach (long attachmentId in await db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.DeletedAt <= cutOff).Select(attachment => attachment.Id).ToListAsync(cancellationToken))
            await PurgeAttachmentAsync(attachmentId, cancellationToken);

        foreach (long commentId in await db.Comments.Where(comment => comment.DeletedAt <= cutOff).Select(comment => comment.Id).ToListAsync(cancellationToken))
            await PurgeCommentAsync(commentId, cancellationToken);
    }

    /// <summary>The id of the row of <paramref name="rows" /> with <paramref name="id" />; refuses with <see cref="Refusal.UnknownDeletedItem" /> when there is none.</summary>
    private static async Task<long> RequireRowAsync<T>(IQueryable<T> rows, long id, CancellationToken cancellationToken) where T : class
    {
        long[] found = await rows.Where(row => EF.Property<long>(row, "Id") == id).Select(row => EF.Property<long>(row, "Id")).ToArrayAsync(cancellationToken);
        return found.Length == 1 ? id : throw new RefusedException(Refusal.UnknownDeletedItem);
    }

    /// <summary>Removes the tasks with their subtasks at any depth, and the files of their attachments.</summary>
    private async Task PurgeTasksAsync(long[] rootIds, CancellationToken cancellationToken)
    {
        long[] taskIds = await db.Tasks.IgnoreQueryFilters().Where(task => rootIds.Contains(task.Id) || task.Ancestors.Any(above => rootIds.Contains(above.AncestorId)))
            .Select(task => task.Id).ToArrayAsync(cancellationToken);
        await changes.ChangeTasksAsync(taskIds, () => RemoveTasksAsync(taskIds, cancellationToken), cancellationToken);
    }

    private async Task PurgeProjectAsync(long projectId, CancellationToken cancellationToken) =>
        await changes.ChangeProjectsAsync([projectId], async () =>
        {
            long[] taskIds = await db.Tasks.IgnoreQueryFilters().Where(task => task.ProjectId == projectId).Select(task => task.Id).ToArrayAsync(cancellationToken);
            await RemoveTasksAsync(taskIds, cancellationToken);
            await changes.DeleteInBulkAsync(db.TaskHomes.IgnoreQueryFilters().Where(home => home.ProjectId == projectId), [], cancellationToken);
            await changes.DeleteInBulkAsync(db.Projects.IgnoreQueryFilters().Where(project => project.Id == projectId), [LiveItem.ProjectList, new LiveItem(LiveItemKind.Project, projectId)], cancellationToken);
        }, cancellationToken);

    private async Task PurgeAttachmentAsync(long attachmentId, CancellationToken cancellationToken)
    {
        long? taskId = await db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.Id == attachmentId).Select(attachment => (long?)attachment.TaskId).SingleOrDefaultAsync(cancellationToken);
        if (taskId is null)
            return;

        await changes.ChangeTasksAsync([taskId.Value], async () =>
        {
            IQueryable<Attachment> rows = db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.Id == attachmentId);
            string[] keys = await rows.Where(attachment => attachment.StorageKey != null).Select(attachment => attachment.StorageKey!).ToArrayAsync(cancellationToken);
            await changes.DeleteInBulkAsync(rows, [new LiveItem(LiveItemKind.Task, taskId.Value)], cancellationToken);
            await ReleaseAsync(keys, cancellationToken);
        }, cancellationToken);
    }

    private async Task PurgeCommentAsync(long commentId, CancellationToken cancellationToken)
    {
        long? taskId = await db.Comments.Where(comment => comment.Id == commentId).Select(comment => (long?)comment.TaskId).SingleOrDefaultAsync(cancellationToken);
        if (taskId is null)
            return;

        await changes.ChangeTasksAsync([taskId.Value], async () =>
        {
            string[] keys = await db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.CommentId == commentId && attachment.StorageKey != null)
                .Select(attachment => attachment.StorageKey!).ToArrayAsync(cancellationToken);
            await changes.DeleteInBulkAsync(db.Comments.Where(comment => comment.Id == commentId), [new LiveItem(LiveItemKind.Task, taskId.Value)], cancellationToken);
            await ReleaseAsync(keys, cancellationToken);
        }, cancellationToken);
    }

    /// <summary>Deletes the tasks, deepest first, and queues the release of their attachments' files, within an open change holding them.</summary>
    private async Task RemoveTasksAsync(long[] taskIds, CancellationToken cancellationToken)
    {
        string[] keys = await db.Attachments.IgnoreQueryFilters().Where(attachment => taskIds.Contains(attachment.TaskId) && attachment.StorageKey != null)
            .Select(attachment => attachment.StorageKey!).ToArrayAsync(cancellationToken);
        var depths = await db.Tasks.IgnoreQueryFilters().Where(task => taskIds.Contains(task.Id)).Select(task => new { task.Id, Depth = task.Ancestors.Count }).ToListAsync(cancellationToken);
        foreach (IGrouping<int, long> level in depths.GroupBy(task => task.Depth, task => task.Id).OrderByDescending(group => group.Key))
        {
            long[] ids = level.ToArray();
            await changes.DeleteInBulkAsync(db.Tasks.IgnoreQueryFilters().Where(task => ids.Contains(task.Id)), ids.Select(id => new LiveItem(LiveItemKind.Task, id)).ToList(), cancellationToken);
        }

        await ReleaseAsync(keys, cancellationToken);
    }

    private async Task ReleaseAsync(string[] keys, CancellationToken cancellationToken)
    {
        foreach (string key in keys)
            await jobs.EnqueueAsync(new ReleaseAttachmentContent(key), cancellationToken);
    }
}
