using Hasana.Domain.Push;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Push;

internal sealed class NoticeDeliveries(HasanaDbContext db, IPushMessages messages, IPushSender sender, TimeProvider clock, ILogger<NoticeDeliveries> logger) : INoticeDeliveries
{
    /// <summary>How many deliveries are read at a time.</summary>
    private const int BATCH_SIZE = 64;

    /// <summary>The most deliveries to one person read at a time.</summary>
    private const int MAX_PER_PERSON = 8;

    /// <summary>The most deliveries one message stands for.</summary>
    private const int MAX_JOINED = 50;

    /// <summary>How long a delivery being sent is kept from other processes.</summary>
    private static readonly TimeSpan LEASE = TimeSpan.FromMinutes(2);

    public async Task<IReadOnlyList<long>> ReadDueAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        IQueryable<NoticeDelivery> due = (await ReadyAsync(cancellationToken)).Where(delivery => delivery.DueAt <= now);
        return await db.People
            .SelectMany(person => due.Where(delivery => delivery.InboxItem.RecipientId == person.Id).OrderBy(delivery => delivery.DueAt).ThenBy(delivery => delivery.Id).Take(MAX_PER_PERSON))
            .OrderBy(delivery => delivery.DueAt).ThenBy(delivery => delivery.Id).Take(BATCH_SIZE).Select(delivery => delivery.Id).ToListAsync(cancellationToken);
    }

    public async Task SendAsync(long deliveryId, CancellationToken cancellationToken)
    {
        IReadOnlyList<NoticeDelivery> taken = await TakeAsync(deliveryId, cancellationToken);
        if (taken.Count == 0)
            return;

        long deviceId = taken[0].PushDeviceId;
        PushDevice? device = await db.PushDevices.AsNoTracking()
            .SingleOrDefaultAsync(target => target.Id == deviceId && db.Organisations.Any(organisation => organisation.IsPushOn), cancellationToken);
        PushOutcome outcome = device is null || device.IsQuiet(clock.GetUtcNow()) ? new PushOutcome(PushResult.Refused) : await TrySendAsync(taken, device, cancellationToken);
        if (outcome.Result == PushResult.Trouble)
        {
            await PostponeAsync(taken, outcome, cancellationToken);
            return;
        }

        if (outcome.Result == PushResult.Gone)
            await ForgetAddressAsync(device!, cancellationToken);

        await DeleteAsync(taken, cancellationToken);
    }

    /// <summary>The deliveries no process is sending that wait for no Reminder hour, due or not.</summary>
    private async Task<IQueryable<NoticeDelivery>> ReadyAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset? heldFrom = await FindHeldFromAsync(cancellationToken);
        return db.NoticeDeliveries.Where(delivery => (delivery.TakenUntil == null || delivery.TakenUntil <= now)
                                                     && (!delivery.ShouldWaitForReminderHour || heldFrom == null || delivery.InboxItem.CreatedAt < heldFrom));
    }

    /// <summary>The start of today while its Reminder hour is still to come; null once it came.</summary>
    private async Task<DateTimeOffset?> FindHeldFromAsync(CancellationToken cancellationToken)
    {
        if (await db.FindCalendarAsync(clock, cancellationToken) is not { } calendar)
            return null;

        int hour = await db.Organisations.Select(organisation => organisation.ReminderHour).SingleAsync(cancellationToken);
        return calendar.TimeOfDay.Hour < hour ? calendar.StartOf(calendar.Today) : null;
    }

    /// <summary>Keeps the delivery with <paramref name="deliveryId" />, first, and those to its device about its task that are ready beside it from other processes; none when it is no longer due.</summary>
    private async Task<IReadOnlyList<NoticeDelivery>> TakeAsync(long deliveryId, CancellationToken cancellationToken)
    {
        var due = await db.NoticeDeliveries.Where(delivery => delivery.Id == deliveryId).Select(delivery => new { delivery.PushDeviceId, delivery.InboxItem.TaskId }).SingleOrDefaultAsync(cancellationToken);
        if (due is null)
            return [];

        List<NoticeDelivery> taken = [];
        await db.ChangeHoldingAsync($"SELECT 1 FROM push_devices WHERE id = {due.PushDeviceId} FOR NO KEY UPDATE", async () =>
        {
            DateTimeOffset now = clock.GetUtcNow();
            IQueryable<NoticeDelivery> ready = await ReadyAsync(cancellationToken);
            taken = await ready.AsNoTracking()
                .Where(delivery => delivery.Id == deliveryId && delivery.DueAt <= now
                                   || delivery.Id != deliveryId && due.TaskId != null && delivery.PushDeviceId == due.PushDeviceId && delivery.InboxItem.TaskId == due.TaskId)
                .OrderBy(delivery => delivery.Id != deliveryId).ThenBy(delivery => delivery.Id).Take(MAX_JOINED).ToListAsync(cancellationToken);
            if (taken.FirstOrDefault()?.Id != deliveryId)
            {
                taken = [];
                return;
            }

            DateTimeOffset takenUntil = now + LEASE;
            await Among(taken).ExecuteUpdateAsync(set => set.SetProperty(delivery => delivery.TakenUntil, takenUntil), cancellationToken);
        });
        return taken;
    }

    private async Task<PushOutcome> TrySendAsync(IReadOnlyList<NoticeDelivery> taken, PushDevice device, CancellationToken cancellationToken)
    {
        try
        {
            PushMessage? message = await messages.TryComposeAsync(taken.Select(delivery => delivery.InboxItemId).ToList(), cancellationToken);
            return message is null ? new PushOutcome(PushResult.Refused) : await sender.SendAsync(device, message, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Notice delivery {DeliveryId} failed", taken[0].Id);
            return new PushOutcome(PushResult.Trouble, Reason: exception.Message);
        }
    }

    /// <summary>
    ///     Saves when each of <paramref name="taken" /> is next tried, drops those with no try left, and keeps the device's others waiting as long when its push service
    ///     asked for a pause.
    /// </summary>
    private async Task PostponeAsync(IReadOnlyList<NoticeDelivery> taken, PushOutcome outcome, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        if (outcome.RetryAfter is { } pause)
        {
            long deviceId = taken[0].PushDeviceId;
            DateTimeOffset pausedUntil = now + pause;
            await db.NoticeDeliveries.Where(waiting => waiting.PushDeviceId == deviceId && waiting.DueAt < pausedUntil)
                .ExecuteUpdateAsync(set => set.SetProperty(waiting => waiting.DueAt, pausedUntil), cancellationToken);
        }

        List<NoticeDelivery> dropped = [];
        foreach (NoticeDelivery delivery in taken)
        {
            if (!delivery.TryPostpone(now, outcome.RetryAfter))
            {
                logger.LogWarning("Notice delivery {DeliveryId} to Push device {DeviceId} dropped after {Failures} failures since {FailingSince:O}. Reason={Reason}",
                    delivery.Id, delivery.PushDeviceId, delivery.Failures, delivery.FailingSince, outcome.Reason);
                dropped.Add(delivery);
                continue;
            }

            await db.NoticeDeliveries.Where(waiting => waiting.Id == delivery.Id).ExecuteUpdateAsync(set => set
                .SetProperty(waiting => waiting.DueAt, delivery.DueAt)
                .SetProperty(waiting => waiting.TakenUntil, (DateTimeOffset?)null)
                .SetProperty(waiting => waiting.Failures, delivery.Failures)
                .SetProperty(waiting => waiting.FailingSince, delivery.FailingSince), cancellationToken);
        }

        await DeleteAsync(dropped, cancellationToken);
    }

    /// <summary>Deletes the deliveries <paramref name="done" />, and what was kept behind their Inbox items once no delivery of those is left.</summary>
    private async Task DeleteAsync(IReadOnlyList<NoticeDelivery> done, CancellationToken cancellationToken)
    {
        if (done.Count == 0)
            return;

        long[] itemIds = done.Select(delivery => delivery.InboxItemId).ToArray();
        await db.ChangeHoldingAsync($"SELECT 1 FROM inbox_items WHERE id = ANY({itemIds}) ORDER BY id FOR NO KEY UPDATE", async () =>
        {
            await Among(done).ExecuteDeleteAsync(cancellationToken);
            await db.InboxItemsDoneBehind().Where(item => itemIds.Contains(item.InFrontId!.Value)).ExecuteDeleteAsync(cancellationToken);
        });
    }

    private IQueryable<NoticeDelivery> Among(IReadOnlyList<NoticeDelivery> deliveries)
    {
        long[] ids = deliveries.Select(delivery => delivery.Id).ToArray();
        return db.NoticeDeliveries.Where(delivery => ids.Contains(delivery.Id));
    }

    /// <summary>Drops the address its push service no longer knows, unless the device gave another meanwhile.</summary>
    private Task ForgetAddressAsync(PushDevice device, CancellationToken cancellationToken) =>
        db.PushDevices.Where(gone => gone.Id == device.Id && gone.Address == device.Address).ExecuteUpdateAsync(set => set.SetProperty(gone => gone.Address, (string?)null), cancellationToken);
}
