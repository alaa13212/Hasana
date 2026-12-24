namespace Hasana.Infrastructure.Push;

/// <summary>The notices on their way to Push devices.</summary>
internal interface INoticeDeliveries
{
    /// <summary>The ids of the next deliveries that are due, the longest due first.</summary>
    Task<IReadOnlyList<long>> ReadDueAsync(CancellationToken cancellationToken);

    /// <summary>Sends the delivery with <paramref name="deliveryId" /> unless another process took it, and settles whether it is done, dropped or tried again later.</summary>
    Task SendAsync(long deliveryId, CancellationToken cancellationToken);
}
