using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Drops the file of an upload nobody posted and no draft holds, and of a purged attachment once no attachment row refers to it.</summary>
internal sealed class ReleaseAttachmentContentHandler(HasanaDbContext db, IWorkChanges changes, IAttachmentStorage storage) : IJobHandler<ReleaseAttachmentContent>
{
    public async Task HandleAsync(ReleaseAttachmentContent job, CancellationToken cancellationToken)
    {
        IQueryable<Attachment> uploads = db.Attachments.Where(attachment => attachment.StorageKey == job.Key && attachment.IsDraft && attachment.DraftId == null);
        long[] taskIds = await uploads.Select(attachment => attachment.TaskId!.Value).ToArrayAsync(cancellationToken);
        if (taskIds.Length > 0)
            await changes.ChangeTasksAsync(taskIds, () => changes.DeleteInBulkAsync(uploads, [], cancellationToken), cancellationToken);

        if (!await db.Attachments.IgnoreQueryFilters().AnyAsync(attachment => attachment.StorageKey == job.Key, cancellationToken))
            await storage.DeleteAsync(job.Key, cancellationToken);
    }
}
