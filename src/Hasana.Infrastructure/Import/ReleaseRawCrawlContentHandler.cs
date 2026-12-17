using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

/// <summary>Deletes from storage the content no Raw crawl item holds any more.</summary>
internal sealed class ReleaseRawCrawlContentHandler(HasanaDbContext db, IAttachmentStorage storage) : IJobHandler<ReleaseRawCrawlContent>
{
    public async Task HandleAsync(ReleaseRawCrawlContent job, CancellationToken cancellationToken)
    {
        string[] held = await db.RawItems.Where(item => job.Keys.Contains(item.StorageKey)).Select(item => item.StorageKey).ToArrayAsync(cancellationToken);
        foreach (string key in job.Keys.Except(held))
            await storage.DeleteAsync(key, cancellationToken);
    }
}
