using Hasana.Domain.Inbox;
using Hasana.Infrastructure.DailyRoutines;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Inbox;

internal sealed class NoticeDeliveries(HasanaDbContext db, INoticeJoiner joiner, IDailyRoutineReminders routineReminders, IEnumerable<INoticeOutlet> outlets, TimeProvider clock, ILogger<NoticeDeliveries> logger) : INoticeDeliveries
{
    /// <summary>How many deliveries are read at a time.</summary>
    private const int BATCH_SIZE = 64;

    /// <summary>The most deliveries read beside the one being sent.</summary>
    private const int MAX_BESIDE = 1_000;

    private const string UNREADABLE = "The message could not be read.";

    /// <summary>How long a delivery being sent is kept from other processes.</summary>
    private static readonly TimeSpan LEASE = TimeSpan.FromMinutes(2);

    public async Task<IReadOnlyList<long>> ReadDueAsync(NoticeChannel channel, CancellationToken cancellationToken)
    {
        int maxPerPerson = OutletOf(channel).MaxAtOnce;
        DateTimeOffset now = clock.GetUtcNow();
        IQueryable<NoticeDelivery> ready = (await ReadyAsync(channel, cancellationToken)).Where(delivery => delivery.DueAt <= now);
        List<NoticeDelivery> due = await db.People
            .SelectMany(person => ready.Where(delivery => delivery.RecipientId == person.Id).OrderBy(delivery => delivery.DueAt).ThenBy(delivery => delivery.Id).Take(maxPerPerson))
            .OrderBy(delivery => delivery.DueAt).ThenBy(delivery => delivery.Id).Take(BATCH_SIZE).Include(delivery => delivery.InboxItem).AsNoTracking().ToListAsync(cancellationToken);
        Dictionary<long, SharedMessageKey> keys = await ReadKeysAsync(due, cancellationToken);
        HashSet<(long ReceiverId, SharedMessageKey Key)> counted = [];
        return due.Where(delivery => !keys.TryGetValue(delivery.Id, out SharedMessageKey key) || counted.Add((delivery.ReceiverId, key))).Select(delivery => delivery.Id).ToList();
    }

    public async Task SendAsync(long deliveryId, CancellationToken cancellationToken)
    {
        IReadOnlyList<NoticeDelivery> beside = await ReadBesideAsync(deliveryId, cancellationToken);
        if (beside.Count == 0)
            return;

        NoticeDelivery picked = beside[0];
        INoticeOutlet outlet = OutletOf(picked.Channel);
        if (await outlet.FindAsync(picked.ReceiverId, cancellationToken) is not { } receiver)
        {
            await DeleteAsync(await TakeAsync(new Asked(picked, [deliveryId]) { OthersIds = beside.Select(delivery => delivery.Id).ToList() }, cancellationToken), cancellationToken);
            return;
        }

        if (await TryJoinAsync(beside, receiver, cancellationToken) is not { } joined)
        {
            await PostponeAsync(await TakeAsync(new Asked(picked, [deliveryId]), cancellationToken), new SendingTrouble(UNREADABLE), cancellationToken);
            return;
        }

        Asked asked = new(picked, joined.MemberIds) { OthersIds = joined.DroppedIds, WaitsUntil = joined.WaitsUntil, IsSent = joined.Message is not null };
        IReadOnlyList<NoticeDelivery> taken = await TakeAsync(asked, cancellationToken);
        if (taken.Count == 0)
            return;

        if (await TrySendAsync(joined, receiver, cancellationToken) is { } trouble)
            await PostponeAsync(taken, trouble, cancellationToken);
        else
            await DeleteAsync(taken, cancellationToken);
    }

    private INoticeOutlet OutletOf(NoticeChannel channel) => outlets.Single(outlet => outlet.Channel == channel);

    /// <summary>The deliveries of <paramref name="channel" /> no process is sending that wait for no Reminder hour and whose receiver is free, due or not.</summary>
    private async Task<IQueryable<NoticeDelivery>> ReadyAsync(NoticeChannel channel, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset? heldFrom = await FindHeldFromAsync(cancellationToken);
        return OutletOf(channel).Free(db.NoticeDeliveries).Where(delivery => delivery.Channel == channel && (delivery.TakenUntil == null || delivery.TakenUntil <= now)
                                                                              && (!delivery.ShouldWaitForReminderHour || heldFrom == null || delivery.InboxItem!.CreatedAt < heldFrom));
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
    ///     The delivery with <paramref name="deliveryId" />, first, and those ready to its receiver that can go in one message with it or with one about its task; none when it is no
    ///     longer due. A reminder of the Daily routine goes alone.
    /// </summary>
    private async Task<IReadOnlyList<NoticeDelivery>> ReadBesideAsync(long deliveryId, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        if (await db.NoticeDeliveries.Where(delivery => delivery.Id == deliveryId).Select(delivery => (NoticeChannel?)delivery.Channel).SingleOrDefaultAsync(cancellationToken) is not { } channel)
            return [];

        IQueryable<NoticeDelivery> ready = (await ReadyAsync(channel, cancellationToken)).AsNoTracking().Include(delivery => delivery.InboxItem);
        if (await ready.SingleOrDefaultAsync(delivery => delivery.Id == deliveryId && delivery.DueAt <= now, cancellationToken) is not { } picked)
            return [];

        if (picked.InboxItem is not { } pickedItem)
            return [picked];

        IQueryable<NoticeDelivery> others = ready.Where(delivery => delivery.ReceiverId == picked.ReceiverId && delivery.Id != deliveryId).OrderBy(delivery => delivery.Id);
        List<NoticeDelivery> found = [picked];
        if (pickedItem.TaskId is { } taskId)
            found.AddRange(await others.Where(delivery => delivery.InboxItem!.TaskId == taskId).Take(MAX_BESIDE).ToListAsync(cancellationToken));

        Dictionary<long, SharedMessageKey> foundKeys = await ReadKeysAsync(found, cancellationToken);
        if (foundKeys.Count == 0)
            return found;

        long[] foundIds = found.Select(delivery => delivery.Id).ToArray();
        List<InboxItem> keyed = found.Where(delivery => foundKeys.ContainsKey(delivery.Id)).Select(delivery => delivery.InboxItem!).ToList();
        string[] groupKeys = keyed.Select(item => item.GroupKey).OfType<string>().Distinct().ToArray();
        Guid[] causeIds = keyed.Where(item => item.GroupKey is null).Select(item => item.CauseId).OfType<Guid>().Distinct().ToArray();
        List<NoticeDelivery> alike = await others
            .Where(delivery => !foundIds.Contains(delivery.Id) && (groupKeys.Contains(delivery.InboxItem!.GroupKey!) || causeIds.Contains(delivery.InboxItem.CauseId!.Value)))
            .Take(MAX_BESIDE - (found.Count - 1)).ToListAsync(cancellationToken);
        Dictionary<long, SharedMessageKey> alikeKeys = await ReadKeysAsync(alike, cancellationToken);
        HashSet<SharedMessageKey> keys = foundKeys.Values.ToHashSet();
        return [.. found, .. alike.Where(delivery => alikeKeys.TryGetValue(delivery.Id, out SharedMessageKey key) && keys.Contains(key))];
    }

    /// <summary>
    ///     What each of <paramref name="deliveries" />, all of one channel, that can go in one message with a count shares with the others of it, by its id; nothing for one on a topic its recipient
    ///     turned off with something kept behind its item, which goes by itself.
    /// </summary>
    private async Task<Dictionary<long, SharedMessageKey>> ReadKeysAsync(IReadOnlyList<NoticeDelivery> deliveries, CancellationToken cancellationToken)
    {
        Dictionary<long, SharedMessageKey> keys = [];
        foreach (NoticeDelivery delivery in deliveries)
        {
            if (delivery.InboxItem is { } item && SharedMessageKey.Of(item) is { } key)
                keys.Add(delivery.Id, key);
        }

        List<NoticeDelivery> keyed = deliveries.Where(delivery => keys.ContainsKey(delivery.Id)).ToList();
        if (keyed.Count == 0)
            return keys;

        Dictionary<long, IReadOnlySet<NoticeTopic>> topics = await ReadTopicsAsync(keyed[0].Channel, keyed.Select(delivery => delivery.RecipientId).Distinct().ToArray(), cancellationToken);
        List<NoticeDelivery> turnedOff = keyed.Where(delivery => !topics[delivery.RecipientId].Contains(delivery.InboxItem!.Topic)).ToList();
        if (turnedOff.Count == 0)
            return keys;

        long[] itemIds = turnedOff.Select(delivery => delivery.InboxItemId!.Value).Distinct().ToArray();
        List<long> inFront = await db.InboxItems.Where(item => itemIds.Contains(item.InFrontId!.Value)).Select(item => item.InFrontId!.Value).Distinct().ToListAsync(cancellationToken);
        foreach (NoticeDelivery delivery in turnedOff.Where(delivery => inFront.Contains(delivery.InboxItemId!.Value)))
            keys.Remove(delivery.Id);

        return keys;
    }

    /// <summary>The topics each of the people with <paramref name="personIds" /> gets through <paramref name="channel" />, by the person's id.</summary>
    private async Task<Dictionary<long, IReadOnlySet<NoticeTopic>>> ReadTopicsAsync(NoticeChannel channel, long[] personIds, CancellationToken cancellationToken)
    {
        ILookup<long, NoticeChoice> chosen = (await db.NoticeChoices.AsNoTracking().Where(choice => personIds.Contains(choice.PersonId)).ToListAsync(cancellationToken)).ToLookup(choice => choice.PersonId);
        return personIds.ToDictionary(personId => personId, IReadOnlySet<NoticeTopic> (personId) =>
            Enum.GetValues<NoticeTopic>().Where(topic => NoticeChoice.IsOnAmong(chosen[personId], new ChannelTopic(channel, topic))).ToHashSet());
    }

    /// <summary>The message to <paramref name="receiver" /> that the first of <paramref name="beside" /> goes in with the others; null when it could not be read.</summary>
    private async Task<JoinedNotices?> TryJoinAsync(IReadOnlyList<NoticeDelivery> beside, INoticeReceiver receiver, CancellationToken cancellationToken)
    {
        NoticeDelivery picked = beside[0];
        try
        {
            if (picked.InboxItem is null)
                return JoinedNotices.OfDailyRoutine(picked.Id, await routineReminders.FindMessageAsync(picked, cancellationToken));

            long recipientId = picked.RecipientId;
            IReadOnlySet<NoticeTopic> topics = (await ReadTopicsAsync(picked.Channel, [recipientId], cancellationToken))[recipientId];
            List<WaitingNotice> waiting = beside.Select(delivery => new WaitingNotice(delivery.Id, delivery.InboxItem!, delivery.QueuedAt)).ToList();
            return await joiner.JoinAsync(new WaitingNotices(waiting[0], waiting, topics) { CanNamePrivateWork = receiver.CanNamePrivateWork }, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Message of notice delivery {DeliveryId} could not be read", picked.Id);
            return null;
        }
    }

    /// <summary>Keeps the deliveries <paramref name="asked" /> for from other processes; none when another process took or postponed a member, or when the members wait longer, which then are due at the end of it.</summary>
    private async Task<IReadOnlyList<NoticeDelivery>> TakeAsync(Asked asked, CancellationToken cancellationToken)
    {
        long[] ids = asked.MemberIds.Union(asked.OthersIds).ToArray();
        List<NoticeDelivery> taken = [];
        INoticeOutlet outlet = OutletOf(asked.Picked.Channel);
        await db.ChangeHoldingAsync(outlet.Hold(asked.Picked.ReceiverId), async () =>
        {
            DateTimeOffset now = clock.GetUtcNow();
            taken = await (await ReadyAsync(asked.Picked.Channel, cancellationToken)).AsNoTracking().Where(delivery => ids.Contains(delivery.Id)).OrderBy(delivery => delivery.Id).ToListAsync(cancellationToken);
            HashSet<long> readyIds = taken.Select(delivery => delivery.Id).ToHashSet();
            if (!asked.MemberIds.All(readyIds.Contains) || taken.All(delivery => delivery.DueAt > now))
            {
                taken = [];
                return;
            }

            if (asked.WaitsUntil is { } until && until > now)
            {
                await Among(taken).Where(delivery => asked.MemberIds.Contains(delivery.Id) && delivery.DueAt < until)
                    .ExecuteUpdateAsync(set => set.SetProperty(delivery => delivery.DueAt, until), cancellationToken);
                taken = [];
                return;
            }

            DateTimeOffset takenUntil = now + LEASE;
            await Among(taken).ExecuteUpdateAsync(set => set.SetProperty(delivery => delivery.TakenUntil, takenUntil), cancellationToken);
            if (asked.IsSent)
                await outlet.NoteSendingAsync(asked.Picked.ReceiverId, cancellationToken);
        });
        return taken;
    }

    /// <summary>Sends the message of <paramref name="joined" />, if there is one, to <paramref name="receiver" />; answers the trouble there was, null for none.</summary>
    private async Task<SendingTrouble?> TrySendAsync(JoinedNotices joined, INoticeReceiver receiver, CancellationToken cancellationToken)
    {
        if (joined.Message is not { } message)
            return null;

        try
        {
            return await receiver.SendAsync(message, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Message of notice deliveries {DeliveryIds} failed", joined.MemberIds);
            return new SendingTrouble(exception.Message);
        }
    }

    /// <summary>Saves when each of <paramref name="taken" /> is next tried, drops those with no try left, and pauses their receiver, or the whole channel, when the other end asked for it.</summary>
    private async Task PostponeAsync(IReadOnlyList<NoticeDelivery> taken, SendingTrouble trouble, CancellationToken cancellationToken)
    {
        if (taken.Count == 0)
            return;

        DateTimeOffset now = clock.GetUtcNow();
        if (trouble.RetryAfter is { } pause)
            await OutletOf(taken[0].Channel).PauseAsync(taken[0].ReceiverId, now + pause, cancellationToken);

        List<NoticeDelivery> dropped = [];
        foreach (NoticeDelivery delivery in taken)
        {
            if (!delivery.TryPostpone(now, trouble.RetryAfter))
            {
                logger.LogWarning("Notice delivery {DeliveryId} to {Channel} receiver {ReceiverId} dropped after {Failures} failures since {FailingSince:O}. Reason={Reason}",
                    delivery.Id, delivery.Channel, delivery.ReceiverId, delivery.Failures, delivery.FailingSince, trouble.Reason);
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

        long[] itemIds = done.Select(delivery => delivery.InboxItemId).OfType<long>().ToArray();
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

    /// <summary>The deliveries to the receiver of <paramref name="Picked" /> a process asks for: those with <paramref name="MemberIds" /> all or none.</summary>
    private sealed record Asked(NoticeDelivery Picked, IReadOnlyList<long> MemberIds)
    {
        /// <summary>The ids of those taken beside the members while no process has them.</summary>
        public IReadOnlyList<long> OthersIds { get; init; } = [];

        /// <summary>Until when the members wait for others to join; null when they wait for none.</summary>
        public DateTimeOffset? WaitsUntil { get; init; }

        /// <summary>Whether a message is sent for them.</summary>
        public bool IsSent { get; init; }
    }
}
