using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Drops the file of an upload nobody posted, and of an attachment taken off.</summary>
internal sealed class ReleaseAttachmentContentHandler(HasanaDbContext db, IAttachmentStorage storage) : IJobHandler<ReleaseAttachmentContent>
{
    public async Task HandleAsync(ReleaseAttachmentContent job, CancellationToken cancellationToken)
    {
        await db.Attachments.Where(attachment => attachment.StorageKey == job.Key && attachment.IsDraft).ExecuteDeleteAsync(cancellationToken);
        if (!await db.Attachments.AnyAsync(attachment => attachment.StorageKey == job.Key, cancellationToken))
            await storage.DeleteAsync(job.Key, cancellationToken);
    }
}
