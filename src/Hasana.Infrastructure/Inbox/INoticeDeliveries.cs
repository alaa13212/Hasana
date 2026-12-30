using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>The notices and the reminders of the Daily routine on their way to Push devices and in Slack.</summary>
internal interface INoticeDeliveries
{
    /// <summary>The ids of the next deliveries of <paramref name="channel" /> that are due and wait for no Reminder hour, the longest due first, only some of one person's at a time and one for all that can go in one message with a count.</summary>
    Task<IReadOnlyList<long>> ReadDueAsync(NoticeChannel channel, CancellationToken cancellationToken);

    /// <summary>Sends the delivery with <paramref name="deliveryId" />, in one message with those to its receiver that wait beside it and join it, unless another process took it or the message waits for more to join, and drops them for a receiver that gets none now, and settles whether each is done, dropped or tried again later.</summary>
    Task SendAsync(long deliveryId, CancellationToken cancellationToken);
}
