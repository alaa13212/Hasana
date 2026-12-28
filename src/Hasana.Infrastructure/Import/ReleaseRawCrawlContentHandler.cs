using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

/// <summary>Deletes from storage the content no Raw crawl item holds any more.</summary>
internal sealed class ReleaseRawCrawlContentHandler(HasanaDbContext db, IAttachmentStorage storage, TimeProvider clock) : IJobHandler<ReleaseRawCrawlContent>
{
    public async Task HandleAsync(ReleaseRawCrawlContent job, CancellationToken cancellationToken)
    {
        var holding = await db.RawItems.Where(item => job.Keys.Contains(item.StorageKey) || job.Keys.Contains(item.PendingKey!))
            .Select(item => new { item.StorageKey, item.PendingKey }).ToListAsync(cancellationToken);
        IEnumerable<string> held = holding.Select(item => item.StorageKey).Concat(holding.Select(item => item.PendingKey).OfType<string>());
        foreach (string key in job.Keys.Except(held))
            await clock.AskStorageAsync(token => storage.DeleteAsync(key, token), cancellationToken);
    }
}
