using Hasana.Application.Inbox;
using Hasana.Domain.Inbox;
using Hasana.Domain.Push;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Push;

/// <summary>Queues a delivery to each Push device of the recipients of notices in every queue but Activity, and of mentions.</summary>
internal sealed class PushNoticeChannel(HasanaDbContext db, TimeProvider clock) : INoticeChannel
{
    public async Task DeliverAsync(IReadOnlyList<DeliveredNotice> notices, CancellationToken cancellationToken)
    {
        List<DeliveredNotice> pushed = notices.Where(notice => IsPushed(notice.Item)).ToList();
        if (pushed.Count == 0)
            return;

        long[] recipientIds = pushed.Select(notice => notice.Recipient.Id).Distinct().ToArray();
        ILookup<long, long> devices = (await db.PushDevices.Where(device => recipientIds.Contains(device.PersonId) && device.Address != null)
            .Select(device => new { device.PersonId, device.Id }).ToListAsync(cancellationToken)).ToLookup(device => device.PersonId, device => device.Id);
        DateTimeOffset dueAt = clock.GetUtcNow() + NoticeDelivery.WAIT;
        foreach (DeliveredNotice notice in pushed)
            db.NoticeDeliveries.AddRange(devices[notice.Recipient.Id].Select(deviceId => new NoticeDelivery { InboxItem = notice.Item, PushDeviceId = deviceId, DueAt = dueAt }));
    }

    private static bool IsPushed(InboxItem item) => item.Queue != InboxQueue.Activity || NoticeFacts.Of(item.Kind).IsMention;
}
