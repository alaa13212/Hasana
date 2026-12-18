using Hasana.Application.Jobs;
using Hasana.Application.LiveUpdates;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.LiveUpdates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Tells the recipient's open pages that an item is back from its snooze.</summary>
internal sealed class SnoozeEndHandler(HasanaDbContext db, ILiveReach reach, TimeProvider clock) : IJobHandler<SnoozeEnd>
{
    public async Task HandleAsync(SnoozeEnd job, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        long? recipientId = await db.InboxItems
            .Where(item => item.Id == job.ItemId && item.ArchivedAt == null && item.SnoozedUntil <= now)
            .Select(item => (long?)item.RecipientId)
            .SingleOrDefaultAsync(cancellationToken);
        if (recipientId is { } id)
            reach.Record(db, [new LiveItem(LiveItemKind.Inbox, id)]);
    }
}
