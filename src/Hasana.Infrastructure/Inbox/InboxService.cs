using Hasana.Application.Inbox;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Inbox;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class InboxService(HasanaDbContext db, IVisibility visibility, IInboxItemReader items, IJobQueue jobs, TimeProvider clock) : IInboxService
{
    public async Task<IReadOnlyList<InboxQueueSummary>> GetQueuesAsync(CancellationToken cancellationToken)
    {
        IQueryable<InboxItem> listed = ListedIn(await OwnAsync(cancellationToken));
        Dictionary<InboxQueue, int> counts = await listed.Where(item => item.SeenAt == null)
            .Select(item => new { item.Queue, item.GroupKey, item.GroupNumber, LoneId = item.GroupKey == null ? item.Id : 0 }).Distinct().GroupBy(row => row.Queue)
            .Select(queue => new { Queue = queue.Key, Count = queue.Count() })
            .ToDictionaryAsync(queue => queue.Queue, queue => queue.Count, cancellationToken);
        return InboxQueueSummary.ListOf(counts);
    }

    public async Task<IReadOnlyList<InboxItemView>> GetItemsAsync(InboxQueue queue, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await items.ReadAsync(InboxReading.OfInbox(scope), ListedIn(items.ReadableBy(scope)).Where(item => item.Queue == queue).OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id), cancellationToken);
    }

    public async Task<IReadOnlyList<InboxItemView>> GetSnoozedAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await items.ReadAsync(InboxReading.OfInbox(scope), items.ReadableBy(scope).Where(item => item.ArchivedAt == null && item.SnoozedUntil > now).OrderBy(item => item.SnoozedUntil).ThenBy(item => item.Id), cancellationToken);
    }

    public async Task<IReadOnlyList<InboxItemView>> GetArchivedAsync(CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await items.ReadAsync(InboxReading.OfInbox(scope), items.ReadableBy(scope).Where(item => item.ArchivedAt != null).OrderByDescending(item => item.ArchivedAt).ThenByDescending(item => item.Id), cancellationToken);
    }

    public async Task MarkQueueSeenAsync(InboxQueue queue, CancellationToken cancellationToken) =>
        await MarkSeenAsync(ListedIn(await OwnAsync(cancellationToken)).Where(item => item.Queue == queue), cancellationToken);

    public async Task MarkItemsSeenAsync(long[] itemIds, CancellationToken cancellationToken) =>
        await MarkSeenAsync((await OwnAsync(cancellationToken)).Where(item => itemIds.Contains(item.Id)), cancellationToken);

    public async Task MarkSeenAsync(long itemId, CancellationToken cancellationToken) => await MarkSeenAsync([await FindAsync(itemId, cancellationToken)], cancellationToken);

    public Task SnoozeAsync(SnoozeInboxItemForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return ChangeAloneAsync(form.ItemId, item => SnoozeAsync(item, form.Period, cancellationToken), cancellationToken);
    }

    public Task SnoozeGroupAsync(SnoozeInboxItemForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return ChangeGroupAsync(form.ItemId, together => SnoozeAsync(together, form.Period, cancellationToken), cancellationToken);
    }

    public Task ArchiveAsync(long itemId, CancellationToken cancellationToken) => ChangeAloneAsync(itemId, item => ArchiveAsync(item, cancellationToken), cancellationToken);

    public Task ArchiveGroupAsync(long itemId, CancellationToken cancellationToken) => ChangeGroupAsync(itemId, together => ArchiveAsync(together, cancellationToken), cancellationToken);

    public Task RestoreAsync(long itemId, CancellationToken cancellationToken) => ChangeAloneAsync(itemId, item => RestoreAsync(item, cancellationToken), cancellationToken);

    public Task RestoreGroupAsync(long itemId, CancellationToken cancellationToken) => ChangeGroupAsync(itemId, together => RestoreAsync(together, cancellationToken), cancellationToken);

    private async Task SnoozeAsync(IReadOnlyList<InboxItem> together, SnoozePeriod period, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        foreach (InboxItem item in together)
            item.Snooze(now, period);

        await jobs.EnqueueAtAsync(new SnoozeEnd(together[0].RecipientId, together[0].SnoozedUntil!.Value), together[0].SnoozedUntil!.Value, cancellationToken);
    }

    private async Task ArchiveAsync(IReadOnlyList<InboxItem> together, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        foreach (InboxItem item in together)
            item.Archive(now);

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task RestoreAsync(IReadOnlyList<InboxItem> together, CancellationToken cancellationToken)
    {
        foreach (InboxItem item in together)
            item.Restore();

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task MarkSeenAsync(IQueryable<InboxItem> listed, CancellationToken cancellationToken) =>
        await MarkSeenAsync(await listed.AsNoTracking().Where(item => item.SeenAt == null).ToListAsync(cancellationToken), cancellationToken);

    private Task MarkSeenAsync(IReadOnlyList<InboxItem> shown, CancellationToken cancellationToken) => ChangeShownAsync(shown, async standing =>
    {
        DateTimeOffset now = clock.GetUtcNow();
        foreach (InboxItem item in standing)
            item.MarkSeen(now);

        await db.SaveChangesAsync(cancellationToken);
    }, cancellationToken);

    /// <summary>Makes <paramref name="change" /> to the item, taken out of its Inbox group for good.</summary>
    private async Task ChangeAloneAsync(long itemId, Func<IReadOnlyList<InboxItem>, Task> change, CancellationToken cancellationToken) =>
        await ChangeShownAsync([await FindAsync(itemId, cancellationToken)], async standing =>
        {
            standing[0].LeaveGroup();
            await change(standing);
        }, cancellationToken);

    /// <summary>
    ///     Makes <paramref name="change" /> to the item and those of its Inbox group that are no newer and put away as it is, if it is, which become a group of their own that takes no
    ///     arrivals.
    /// </summary>
    private async Task ChangeGroupAsync(long itemId, Func<IReadOnlyList<InboxItem>, Task> change, CancellationToken cancellationToken)
    {
        InboxItem shown = await FindAsync(itemId, cancellationToken);
        List<InboxItem> group = shown.GroupKey is null ? [shown] : await (await OwnAsync(cancellationToken)).AsNoTracking()
            .Where(item => item.GroupKey == shown.GroupKey && item.GroupNumber == shown.GroupNumber && item.ArchivedAt == shown.ArchivedAt && item.SnoozedUntil == shown.SnoozedUntil
                           && (item.CreatedAt < shown.CreatedAt || item.CreatedAt == shown.CreatedAt && item.Id <= shown.Id))
            .ToListAsync(cancellationToken);
        await ChangeShownAsync(group, async standing =>
        {
            int last = await db.InboxItems.Where(item => item.RecipientId == shown.RecipientId && item.GroupKey == shown.GroupKey).MaxAsync(item => item.GroupNumber, cancellationToken);
            foreach (InboxItem item in standing)
                item.MoveToClosedGroup(last + 1);

            await change(standing);
        }, cancellationToken);
    }

    /// <summary>Makes <paramref name="change" /> to those of <paramref name="shown" />, the caller's items as read before, that still stand as they were read, if any, holding them with their Inbox groups.</summary>
    private async Task ChangeShownAsync(IReadOnlyList<InboxItem> shown, Func<IReadOnlyList<InboxItem>, Task> change, CancellationToken cancellationToken)
    {
        if (shown.Count == 0)
            return;

        Dictionary<long, InboxItem> earlier = shown.ToDictionary(item => item.Id);
        long[] itemIds = earlier.Keys.ToArray();
        await db.ChangeHoldingInboxItemsAsync(shown, async () =>
        {
            List<InboxItem> held = await db.InboxItems.Where(item => itemIds.Contains(item.Id)).ToListAsync(cancellationToken);
            List<InboxItem> standing = held.Where(item => item.StandsAs(earlier[item.Id])).ToList();
            if (standing.Count > 0)
                await change(standing);
        });
    }

    /// <summary>The items the caller may read, archived and snoozed ones too.</summary>
    private async Task<IQueryable<InboxItem>> OwnAsync(CancellationToken cancellationToken) => items.ReadableBy(await visibility.GetScopeAsync(cancellationToken));

    private IQueryable<InboxItem> ListedIn(IQueryable<InboxItem> own)
    {
        DateTimeOffset now = clock.GetUtcNow();
        return own.Where(item => item.ArchivedAt == null && (item.SnoozedUntil == null || item.SnoozedUntil <= now));
    }

    /// <summary>One of the caller's items as it stands now, not to be changed.</summary>
    private async Task<InboxItem> FindAsync(long itemId, CancellationToken cancellationToken) =>
        await (await OwnAsync(cancellationToken)).AsNoTracking().SingleOrDefaultAsync(item => item.Id == itemId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownInboxItem);
}
