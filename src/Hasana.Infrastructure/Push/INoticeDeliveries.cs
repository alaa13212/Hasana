namespace Hasana.Infrastructure.Push;

/// <summary>The notices on their way to Push devices.</summary>
internal interface INoticeDeliveries
{
    /// <summary>The ids of the next deliveries that are due and wait for no Reminder hour, the longest due first, only some of one person's at a time and one for all that can go in one message with a count.</summary>
    Task<IReadOnlyList<long>> ReadDueAsync(CancellationToken cancellationToken);

    /// <summary>Sends the delivery with <paramref name="deliveryId" />, in one message with those to its device that wait beside it and join it, unless another process took it or the message waits for more to join, and drops them for a quiet device, and settles whether each is done, dropped or tried again later.</summary>
    Task SendAsync(long deliveryId, CancellationToken cancellationToken);
}
