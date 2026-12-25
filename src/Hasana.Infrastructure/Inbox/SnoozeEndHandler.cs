using Hasana.Application.Jobs;
using Hasana.Application.LiveUpdates;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.LiveUpdates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Tells the recipient's open pages that items are back from their snooze.</summary>
internal sealed class SnoozeEndHandler(HasanaDbContext db, ILiveReach reach, TimeProvider clock) : IJobHandler<SnoozeEnd>
{
    /// <summary>The most a stored moment may be short of the one it was given.</summary>
    private static readonly TimeSpan PRECISION = TimeSpan.FromMilliseconds(1);

    public async Task HandleAsync(SnoozeEnd job, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset since = job.Until - PRECISION;
        if (await db.InboxItems.AnyAsync(item => item.RecipientId == job.RecipientId && item.ArchivedAt == null && item.SnoozedUntil <= now && item.SnoozedUntil >= since, cancellationToken))
            reach.Record(db, [new LiveItem(LiveItemKind.Inbox, job.RecipientId)]);
    }
}
