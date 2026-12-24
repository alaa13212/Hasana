using Hasana.Domain.Push;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Push;

internal sealed class NoticeDeliveries(HasanaDbContext db, IPushMessages messages, IPushSender sender, TimeProvider clock, ILogger<NoticeDeliveries> logger) : INoticeDeliveries
{
    /// <summary>How many deliveries are read at a time.</summary>
    private const int BATCH_SIZE = 64;

    /// <summary>How long a delivery being sent is kept from other processes.</summary>
    private static readonly TimeSpan LEASE = TimeSpan.FromMinutes(2);

    public async Task<IReadOnlyList<long>> ReadDueAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        return await db.NoticeDeliveries.Where(delivery => delivery.DueAt <= now).OrderBy(delivery => delivery.DueAt).ThenBy(delivery => delivery.Id)
            .Take(BATCH_SIZE).Select(delivery => delivery.Id).ToListAsync(cancellationToken);
    }

    public async Task SendAsync(long deliveryId, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset leasedUntil = now + LEASE;
        if (await db.NoticeDeliveries.Where(due => due.Id == deliveryId && due.DueAt <= now).ExecuteUpdateAsync(set => set.SetProperty(due => due.DueAt, leasedUntil), cancellationToken) == 0)
            return;

        NoticeDelivery? delivery = await db.NoticeDeliveries.AsNoTracking().SingleOrDefaultAsync(taken => taken.Id == deliveryId, cancellationToken);
        if (delivery is null)
            return;

        PushDevice? device = await db.PushDevices.AsNoTracking().SingleOrDefaultAsync(target => target.Id == delivery.PushDeviceId && target.Address != null, cancellationToken);
        PushOutcome outcome = device is null ? new PushOutcome(PushResult.Refused) : await TrySendAsync(delivery, device, cancellationToken);
        if (outcome.Result == PushResult.Trouble && await TryPostponeAsync(delivery, outcome, cancellationToken))
            return;

        if (outcome.Result == PushResult.Gone)
            await ForgetAddressAsync(device!, cancellationToken);

        await db.NoticeDeliveries.Where(done => done.Id == deliveryId).ExecuteDeleteAsync(cancellationToken);
    }

    private async Task<PushOutcome> TrySendAsync(NoticeDelivery delivery, PushDevice device, CancellationToken cancellationToken)
    {
        try
        {
            PushMessage? message = await messages.TryComposeAsync(delivery.InboxItemId, cancellationToken);
            return message is null ? new PushOutcome(PushResult.Refused) : await sender.SendAsync(device, message, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Notice delivery {DeliveryId} failed", delivery.Id);
            return new PushOutcome(PushResult.Trouble, Reason: exception.Message);
        }
    }

    /// <summary>
    ///     Saves when <paramref name="delivery" /> is next tried, false when no try is left, and keeps the device's others waiting as long when its push service
    ///     asked for a pause.
    /// </summary>
    private async Task<bool> TryPostponeAsync(NoticeDelivery delivery, PushOutcome outcome, CancellationToken cancellationToken)
    {
        bool hasTryLeft = delivery.TryPostpone(clock.GetUtcNow(), outcome.RetryAfter);
        if (outcome.RetryAfter is not null)
        {
            await db.NoticeDeliveries.Where(waiting => waiting.PushDeviceId == delivery.PushDeviceId && waiting.DueAt < delivery.DueAt)
                .ExecuteUpdateAsync(set => set.SetProperty(waiting => waiting.DueAt, delivery.DueAt), cancellationToken);
        }

        if (!hasTryLeft)
        {
            logger.LogWarning("Notice delivery {DeliveryId} to Push device {DeviceId} dropped after {Failures} failures since {FailingSince:O}. Reason={Reason}",
                delivery.Id, delivery.PushDeviceId, delivery.Failures, delivery.FailingSince, outcome.Reason);
            return false;
        }

        await db.NoticeDeliveries.Where(waiting => waiting.Id == delivery.Id).ExecuteUpdateAsync(set => set
            .SetProperty(waiting => waiting.DueAt, delivery.DueAt)
            .SetProperty(waiting => waiting.Failures, delivery.Failures)
            .SetProperty(waiting => waiting.FailingSince, delivery.FailingSince), cancellationToken);
        return true;
    }

    /// <summary>Drops the address its push service no longer knows, unless the device gave another meanwhile.</summary>
    private Task ForgetAddressAsync(PushDevice device, CancellationToken cancellationToken) =>
        db.PushDevices.Where(gone => gone.Id == device.Id && gone.Address == device.Address).ExecuteUpdateAsync(set => set.SetProperty(gone => gone.Address, (string?)null), cancellationToken);
}
