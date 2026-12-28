using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Drops the file, with its small copy, of an upload nobody posted or sent and no draft holds, of a copy made for an import that failed, and of a purged attachment once no attachment row refers to it; the upload counts as being received no more.</summary>
internal sealed class ReleaseAttachmentContentHandler(HasanaDbContext db, IWorkChanges changes, IAttachmentStorage storage, TimeProvider clock) : IJobHandler<ReleaseAttachmentContent>
{
    public async Task HandleAsync(ReleaseAttachmentContent job, CancellationToken cancellationToken)
    {
        await db.UploadsInProgress.Where(upload => upload.StorageKey == job.Key).ExecuteDeleteAsync(cancellationToken);
        IQueryable<Attachment> uploads = db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.StorageKey == job.Key && attachment.IsDraft && attachment.DraftId == null);
        List<AttachmentHolder> holders = await uploads.Select(AttachmentHolder.Of).ToListAsync(cancellationToken);
        if (holders.Count > 0)
            await changes.ChangeHoldersAsync(holders, () => changes.DeleteInBulkAsync(uploads, [], cancellationToken), cancellationToken);

        if (await db.Attachments.IgnoreQueryFilters().AnyAsync(attachment => attachment.StorageKey == job.Key, cancellationToken))
            return;

        await clock.AskStorageAsync(token => storage.DeleteAsync(job.Key.ToSmallCopyKey(), token), cancellationToken);
        await clock.AskStorageAsync(token => storage.DeleteAsync(job.Key, token), cancellationToken);
    }
}
