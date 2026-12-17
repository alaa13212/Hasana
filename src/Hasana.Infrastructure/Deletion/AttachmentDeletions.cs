using Hasana.Application.Deletion;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

/// <summary>What the deleted list, restoring and purging do for deleted attachments.</summary>
internal sealed class AttachmentDeletions(HasanaDbContext db, IWorkChanges changes, IActivityLog activity, ITaskRemoval removal, IDeletedContainers containers, IRichText richText) : IDeletedKindHandler
{
    public DeletedKind Kind => DeletedKind.Attachment;

    public async Task<IReadOnlyList<DeletedItem>> ReadAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Attachments.IgnoreQueryFilters().AsNoTracking()
            .Where(attachment => attachment.DeletedAt != null)
            .Select(attachment => new
            {
                attachment.Id,
                attachment.Name,
                attachment.TaskId,
                Within = attachment.Task.Name,
                attachment.Task.ProjectId,
                CommentBody = attachment.Comment != null && attachment.Comment.DeletedAt != null
                    ? attachment.Comment.Body
                    : null,
                CommentFileIds = attachment.Comment!.Attachments.Select(file => file.Id).ToList(),
                attachment.DeletedBy,
                DeletedAt = attachment.DeletedAt!.Value,
            })
            .ToListAsync(cancellationToken);
        DeletedContainerLookup lookup = await containers.LoadAsync(rows.Select(row => row.TaskId).Distinct().ToArray(), cancellationToken);
        IReadOnlyList<string> excerpts = await richText.ExcerptAsync(rows.Select(row => CommentDeletions.WordsOf(row.CommentBody ?? string.Empty, row.CommentFileIds)).ToList(), CommentDeletions.EXCERPT_LENGTH, cancellationToken);
        return rows.Select((row, index) => DeletedItem.From(Kind, new DeletedRow(row.Id, row.Name, row.Within, row.DeletedBy!, row.DeletedAt)
        {
            DeletedWithin = lookup.OfTask(new TaskPlace(row.TaskId, row.ProjectId), true) ?? (row.CommentBody is null ? null : new DeletedContainer(DeletedKind.Comment, excerpts[index])),
        })).ToList();
    }

    public async Task RestoreAsync(long id, CancellationToken cancellationToken)
    {
        long taskId = await db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.Id == id && attachment.DeletedAt != null).Select(attachment => (long?)attachment.TaskId).SingleOrDefaultAsync(cancellationToken)
                      ?? throw new RefusedException(Refusal.UnknownDeletedItem);
        await changes.ChangeTasksAsync([taskId], async () =>
        {
            Attachment attachment = await db.Attachments.IgnoreQueryFilters().Include(item => item.Comment).SingleOrDefaultAsync(item => item.Id == id && item.DeletedAt != null, cancellationToken)
                                    ?? throw new RefusedException(Refusal.UnknownDeletedItem);
            TaskItem task = await db.Tasks.SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken) ?? throw new RefusedException(Refusal.DeletedWithin);
            if (attachment.Comment is { IsDeleted: true })
                throw new RefusedException(Refusal.DeletedWithin);

            attachment.Restore();
            if (attachment.CommentId is null)
                activity.Record(task, new ActivityChange(attachment.IsOnRound ? ActivityKind.ReviewAttachmentRestored : ActivityKind.AttachmentRestored, To: attachment.Name));
        }, cancellationToken);
    }

    public async Task<bool> PurgeAsync(PurgeTarget target, CancellationToken cancellationToken)
    {
        long id = target.Id;
        long? taskId = await db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.Id == id).Select(attachment => (long?)attachment.TaskId).SingleOrDefaultAsync(cancellationToken);
        if (taskId is null)
            return false;

        bool isPurged = false;
        await changes.ChangeTasksAsync([taskId.Value], async () =>
        {
            IQueryable<Attachment> rows = db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.Id == id && attachment.DeletedAt != null && (target.OlderThan == null || attachment.DeletedAt <= target.OlderThan));
            string[] keys = await rows.Where(attachment => attachment.StorageKey != null).Select(attachment => attachment.StorageKey!).ToArrayAsync(cancellationToken);
            isPurged = await rows.AnyAsync(cancellationToken);
            if (!isPurged)
                return;

            await changes.DeleteInBulkAsync(rows, [new LiveItem(LiveItemKind.Task, taskId.Value)], cancellationToken);
            await removal.ReleaseAsync(keys, cancellationToken);
        }, cancellationToken);
        return isPurged;
    }

    public async Task<IReadOnlyList<long>> ExpiredAsync(DateTimeOffset cutOff, CancellationToken cancellationToken) =>
        await db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.DeletedAt <= cutOff).Select(attachment => attachment.Id).ToListAsync(cancellationToken);
}
