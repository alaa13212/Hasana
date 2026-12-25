using Hasana.Application.Push;
using Hasana.Domain.Inbox;
using Hasana.Domain.Push;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Push;

internal sealed class NoticeDeliveries(HasanaDbContext db, INoticeJoiner joiner, IPushSender sender, TimeProvider clock, ILogger<NoticeDeliveries> logger) : INoticeDeliveries
{
    /// <summary>How many deliveries are read at a time.</summary>
    private const int BATCH_SIZE = 64;

    /// <summary>The most deliveries to one person read at a time.</summary>
    private const int MAX_PER_PERSON = 8;

    /// <summary>The most deliveries read at a time to go in one message.</summary>
    private const int MAX_BESIDE = 1_000;

    private const string UNREADABLE = "The message could not be read.";

    /// <summary>How long a delivery being sent is kept from other processes.</summary>
    private static readonly TimeSpan LEASE = TimeSpan.FromMinutes(2);

    public async Task<IReadOnlyList<long>> ReadDueAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        IQueryable<NoticeDelivery> ready = (await ReadyAsync(cancellationToken)).Where(delivery => delivery.DueAt <= now);
        List<NoticeDelivery> due = await db.People
            .SelectMany(person => ready.Where(delivery => delivery.InboxItem.RecipientId == person.Id).OrderBy(delivery => delivery.DueAt).ThenBy(delivery => delivery.Id).Take(MAX_PER_PERSON))
            .OrderBy(delivery => delivery.DueAt).ThenBy(delivery => delivery.Id).Take(BATCH_SIZE).Include(delivery => delivery.InboxItem).AsNoTracking().ToListAsync(cancellationToken);
        return due.DistinctBy(delivery => (delivery.PushDeviceId, Key: SharedMessageKey.Of(delivery.InboxItem), LoneId: SharedMessageKey.Of(delivery.InboxItem) is null ? delivery.Id : 0)).Select(delivery => delivery.Id).ToList();
    }

    public async Task SendAsync(long deliveryId, CancellationToken cancellationToken)
    {
        IReadOnlyList<NoticeDelivery> beside = await ReadBesideAsync(deliveryId, cancellationToken);
        if (beside.Count == 0)
            return;

        long deviceId = beside[0].PushDeviceId;
        PushDevice? device = await db.PushDevices.AsNoTracking()
            .SingleOrDefaultAsync(target => target.Id == deviceId && db.Organisations.Any(organisation => organisation.IsPushOn), cancellationToken);
        if (device is null || device.IsQuiet(clock.GetUtcNow()))
        {
            await DeleteAsync(await TakeAsync(new JoinedNotices([deliveryId], beside.Select(delivery => delivery.Id).ToList(), null), deviceId, cancellationToken), cancellationToken);
            return;
        }

        if (await TryJoinAsync(deliveryId, beside, cancellationToken) is not { } joined)
        {
            await PostponeAsync(await TakeAsync(new JoinedNotices([deliveryId], [], null), deviceId, cancellationToken), new PushOutcome(PushResult.Trouble, Reason: UNREADABLE), cancellationToken);
            return;
        }

        if (joined.WaitsUntil is { } until && until > clock.GetUtcNow())
        {
            await db.NoticeDeliveries.Where(delivery => joined.MemberIds.Contains(delivery.Id) && delivery.DueAt < until)
                .ExecuteUpdateAsync(set => set.SetProperty(delivery => delivery.DueAt, until), cancellationToken);
            return;
        }

        IReadOnlyList<NoticeDelivery> taken = await TakeAsync(joined, deviceId, cancellationToken);
        if (taken.Count == 0)
            return;

        PushOutcome outcome = joined.Message is null ? new PushOutcome(PushResult.Refused) : await TrySendAsync(joined.Message, device, cancellationToken);
        if (outcome.Result == PushResult.Trouble)
        {
            await PostponeAsync(taken, outcome, cancellationToken);
            return;
        }

        if (outcome.Result == PushResult.Gone)
            await ForgetAddressAsync(device, cancellationToken);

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

    /// <summary>
    ///     The delivery with <paramref name="deliveryId" />, first, and those ready to its device that can go in one message with it or with one about its task; none when it is no
    ///     longer due.
    /// </summary>
    private async Task<IReadOnlyList<NoticeDelivery>> ReadBesideAsync(long deliveryId, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        IQueryable<NoticeDelivery> ready = (await ReadyAsync(cancellationToken)).AsNoTracking().Include(delivery => delivery.InboxItem);
        if (await ready.SingleOrDefaultAsync(delivery => delivery.Id == deliveryId && delivery.DueAt <= now, cancellationToken) is not { } picked)
            return [];

        IQueryable<NoticeDelivery> others = ready.Where(delivery => delivery.PushDeviceId == picked.PushDeviceId && delivery.Id != deliveryId).OrderBy(delivery => delivery.Id);
        List<NoticeDelivery> found = [picked];
        if (picked.InboxItem.TaskId is { } taskId)
            found.AddRange(await others.Where(delivery => delivery.InboxItem.TaskId == taskId).Take(MAX_BESIDE).ToListAsync(cancellationToken));

        HashSet<SharedMessageKey> keys = found.Select(delivery => SharedMessageKey.Of(delivery.InboxItem)).OfType<SharedMessageKey>().ToHashSet();
        if (keys.Count == 0)
            return found;

        string[] groupKeys = found.Select(delivery => delivery.InboxItem.GroupKey).OfType<string>().Distinct().ToArray();
        Guid[] causeIds = found.Select(delivery => delivery.InboxItem.CauseId).OfType<Guid>().Distinct().ToArray();
        List<NoticeDelivery> alike = await others.Where(delivery => groupKeys.Contains(delivery.InboxItem.GroupKey!) || causeIds.Contains(delivery.InboxItem.CauseId!.Value)).Take(MAX_BESIDE).ToListAsync(cancellationToken);
        return found.Concat(alike.Where(delivery => SharedMessageKey.Of(delivery.InboxItem) is { } key && keys.Contains(key))).DistinctBy(delivery => delivery.Id).ToList();
    }

    /// <summary>The message that the delivery with <paramref name="deliveryId" /> goes in with those of <paramref name="beside" />; null when it could not be read.</summary>
    private async Task<JoinedNotices?> TryJoinAsync(long deliveryId, IReadOnlyList<NoticeDelivery> beside, CancellationToken cancellationToken)
    {
        try
        {
            long recipientId = beside[0].InboxItem.RecipientId;
            List<PushChoice> chosen = await db.PushChoices.AsNoTracking().Where(choice => choice.PersonId == recipientId).ToListAsync(cancellationToken);
            HashSet<NoticeTopic> topics = PushChoiceView.ListOf(chosen).Where(choice => choice.IsOn).Select(choice => choice.Topic).ToHashSet();
            List<WaitingNotice> waiting = beside.Select(delivery => new WaitingNotice(delivery.Id, delivery.InboxItem, delivery.QueuedAt)).ToList();
            return await joiner.JoinAsync(new WaitingNotices(deliveryId, waiting, topics), cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Message of notice delivery {DeliveryId} could not be read", deliveryId);
            return null;
        }
    }

    /// <summary>Keeps the members of <paramref name="joined" /> to the device with <paramref name="deviceId" />, and those dropped with them, from other processes; none when another process took or postponed a member.</summary>
    private async Task<IReadOnlyList<NoticeDelivery>> TakeAsync(JoinedNotices joined, long deviceId, CancellationToken cancellationToken)
    {
        long[] ids = joined.MemberIds.Union(joined.DroppedIds).ToArray();
        List<NoticeDelivery> taken = [];
        await db.ChangeHoldingAsync($"SELECT 1 FROM push_devices WHERE id = {deviceId} FOR NO KEY UPDATE", async () =>
        {
            DateTimeOffset now = clock.GetUtcNow();
            taken = await (await ReadyAsync(cancellationToken)).AsNoTracking().Where(delivery => ids.Contains(delivery.Id)).OrderBy(delivery => delivery.Id).ToListAsync(cancellationToken);
            HashSet<long> readyIds = taken.Select(delivery => delivery.Id).ToHashSet();
            if (!joined.MemberIds.All(readyIds.Contains) || taken.All(delivery => delivery.DueAt > now))
            {
                taken = [];
                return;
            }

            DateTimeOffset takenUntil = now + LEASE;
            await Among(taken).ExecuteUpdateAsync(set => set.SetProperty(delivery => delivery.TakenUntil, takenUntil), cancellationToken);
        });
        return taken;
    }

    private async Task<PushOutcome> TrySendAsync(NoticeMessage message, PushDevice device, CancellationToken cancellationToken)
    {
        try
        {
            return await sender.SendAsync(device, PushMessage.From(message), cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Message to Push device {DeviceId} failed", device.Id);
            return new PushOutcome(PushResult.Trouble, Reason: exception.Message);
        }
    }

    /// <summary>
    ///     Saves when each of <paramref name="taken" /> is next tried, drops those with no try left, and keeps the device's others waiting as long when its push service
    ///     asked for a pause.
    /// </summary>
    private async Task PostponeAsync(IReadOnlyList<NoticeDelivery> taken, PushOutcome outcome, CancellationToken cancellationToken)
    {
        if (taken.Count == 0)
            return;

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
