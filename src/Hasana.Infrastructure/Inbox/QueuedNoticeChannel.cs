using Hasana.Application.Inbox;
using Hasana.Domain.Inbox;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Queues a delivery to each receiver the recipients of notices have in every channel that queues, whatever they chose, and keeps what stands behind each notice until its deliveries are done.</summary>
internal sealed class QueuedNoticeChannel(HasanaDbContext db, IEnumerable<INoticeReceivers> channels, TimeProvider clock) : INoticeChannel
{
    public async Task DeliverAsync(IReadOnlyList<DeliveredNotice> notices, CancellationToken cancellationToken)
    {
        long[] recipientIds = notices.Select(notice => notice.Recipient.Id).Distinct().ToArray();
        List<Receivers> receivers = [];
        foreach (INoticeReceivers channel in channels)
            receivers.Add(new Receivers(channel.Channel, await channel.FindAsync(recipientIds, cancellationToken)));

        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset dueAt = now + NoticeWait.QUIET;
        foreach (DeliveredNotice notice in notices)
        {
            List<NoticeDelivery> deliveries = receivers.SelectMany(found => found.IdsByPerson[notice.Recipient.Id].Select(receiverId => new NoticeDelivery
            {
                RecipientId = notice.Recipient.Id,
                InboxItem = notice.Item,
                Channel = found.Channel,
                ReceiverId = receiverId,
                QueuedAt = now,
                DueAt = dueAt,
                ShouldWaitForReminderHour = notice.Notice.ShouldWaitForReminderHour,
            })).ToList();
            if (deliveries.Count == 0)
                continue;

            db.NoticeDeliveries.AddRange(deliveries);
            db.InboxItems.AddRange(notice.Behind);
        }
    }

    public async Task KeepBehindAsync(IReadOnlyList<InboxItem> behind, CancellationToken cancellationToken)
    {
        if (behind.Count == 0)
            return;

        long[] inFrontIds = behind.Select(item => item.InFront!.Id).Distinct().ToArray();
        HashSet<long> waiting = (await db.NoticeDeliveries.Where(delivery => inFrontIds.Contains(delivery.InboxItemId!.Value)).Select(delivery => delivery.InboxItemId!.Value).ToListAsync(cancellationToken)).ToHashSet();
        foreach (InboxItem item in behind)
        {
            if (waiting.Contains(item.InFront!.Id))
                db.InboxItems.Add(item);
        }
    }

    /// <summary>The ids of the receivers people have in <paramref name="Channel" />, by the person's id.</summary>
    private sealed record Receivers(NoticeChannel Channel, ILookup<long, long> IdsByPerson);
}
