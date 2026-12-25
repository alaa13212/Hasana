namespace Hasana.Infrastructure.Push;

/// <summary>The notices on their way to Push devices.</summary>
internal interface INoticeDeliveries
{
    /// <summary>The ids of the next deliveries that are due and wait for no Reminder hour, the longest due first and only some of one person's at a time.</summary>
    Task<IReadOnlyList<long>> ReadDueAsync(CancellationToken cancellationToken);

    /// <summary>Sends the delivery with <paramref name="deliveryId" />, in one message with those to its device about its task that wait beside it, unless another process took it, and drops them for a quiet device, and settles whether each is done, dropped or tried again later.</summary>
    Task SendAsync(long deliveryId, CancellationToken cancellationToken);
}
