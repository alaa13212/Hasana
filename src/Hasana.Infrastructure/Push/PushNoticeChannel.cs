using Hasana.Application.Inbox;
using Hasana.Domain.Inbox;
using Hasana.Domain.Push;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Push;

/// <summary>Queues a delivery to each Push device of the recipients of notices that is not quiet, whatever they chose, while push is on for the organisation, and keeps what stands behind each notice until its deliveries are done.</summary>
internal sealed class PushNoticeChannel(HasanaDbContext db, TimeProvider clock) : INoticeChannel
{
    public async Task DeliverAsync(IReadOnlyList<DeliveredNotice> notices, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset quietSince = now - PushDevice.QUIET_AFTER;
        long[] recipientIds = notices.Select(notice => notice.Recipient.Id).Distinct().ToArray();
        ILookup<long, long> devices = (await db.PushDevices
            .Where(device => recipientIds.Contains(device.PersonId) && device.Address != null && device.LastUsedAt > quietSince && db.Organisations.Any(organisation => organisation.IsPushOn))
            .Select(device => new { device.PersonId, device.Id }).ToListAsync(cancellationToken)).ToLookup(device => device.PersonId, device => device.Id);
        DateTimeOffset dueAt = now + NoticeWait.QUIET;
        foreach (DeliveredNotice notice in notices.Where(notice => devices.Contains(notice.Recipient.Id)))
        {
            db.NoticeDeliveries.AddRange(devices[notice.Recipient.Id].Select(deviceId =>
                new NoticeDelivery { InboxItem = notice.Item, PushDeviceId = deviceId, QueuedAt = now, DueAt = dueAt, ShouldWaitForReminderHour = notice.Notice.ShouldWaitForReminderHour }));
            db.InboxItems.AddRange(notice.Behind);
        }
    }

    public async Task KeepBehindAsync(IReadOnlyList<InboxItem> behind, CancellationToken cancellationToken)
    {
        if (behind.Count == 0)
            return;

        long[] inFrontIds = behind.Select(item => item.InFront!.Id).Distinct().ToArray();
        HashSet<long> waiting = (await db.NoticeDeliveries.Where(delivery => inFrontIds.Contains(delivery.InboxItemId)).Select(delivery => delivery.InboxItemId).ToListAsync(cancellationToken)).ToHashSet();
        foreach (InboxItem item in behind)
        {
            if (waiting.Contains(item.InFront!.Id))
                db.InboxItems.Add(item);
        }
    }
}
