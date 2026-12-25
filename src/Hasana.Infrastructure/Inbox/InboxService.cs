using Hasana.Application.Inbox;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Inbox;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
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
        return await items.ReadAsync(scope, ListedIn(items.ReadableBy(scope)).Where(item => item.Queue == queue).OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id), cancellationToken);
    }

    public async Task<IReadOnlyList<InboxItemView>> GetSnoozedAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await items.ReadAsync(scope, items.ReadableBy(scope).Where(item => item.ArchivedAt == null && item.SnoozedUntil > now).OrderBy(item => item.SnoozedUntil).ThenBy(item => item.Id), cancellationToken);
    }

    public async Task<IReadOnlyList<InboxItemView>> GetArchivedAsync(CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await items.ReadAsync(scope, items.ReadableBy(scope).Where(item => item.ArchivedAt != null).OrderByDescending(item => item.ArchivedAt).ThenByDescending(item => item.Id), cancellationToken);
    }

    public async Task MarkQueueSeenAsync(InboxQueue queue, CancellationToken cancellationToken) =>
        await MarkSeenAsync(ListedIn(await OwnAsync(cancellationToken)).Where(item => item.Queue == queue), cancellationToken);

    public async Task MarkItemsSeenAsync(long[] itemIds, CancellationToken cancellationToken) =>
        await MarkSeenAsync((await OwnAsync(cancellationToken)).Where(item => itemIds.Contains(item.Id)), cancellationToken);

    public async Task MarkSeenAsync(long itemId, CancellationToken cancellationToken)
    {
        InboxItem item = await FindAsync(itemId, cancellationToken);
        item.MarkSeen(clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task SnoozeAsync(SnoozeInboxItemForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await SnoozeAsync(await TakeOutAsync(form.ItemId, cancellationToken), form.Period, cancellationToken);
    }

    public async Task SnoozeGroupAsync(SnoozeInboxItemForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await SnoozeAsync(await CloseGroupAsync(form.ItemId, cancellationToken), form.Period, cancellationToken);
    }

    public async Task ArchiveAsync(long itemId, CancellationToken cancellationToken) => await ArchiveAsync(await TakeOutAsync(itemId, cancellationToken), cancellationToken);

    public async Task ArchiveGroupAsync(long itemId, CancellationToken cancellationToken) => await ArchiveAsync(await CloseGroupAsync(itemId, cancellationToken), cancellationToken);

    public async Task RestoreAsync(long itemId, CancellationToken cancellationToken) => await RestoreAsync(await TakeOutAsync(itemId, cancellationToken), cancellationToken);

    public async Task RestoreGroupAsync(long itemId, CancellationToken cancellationToken) => await RestoreAsync(await CloseGroupAsync(itemId, cancellationToken), cancellationToken);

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

    /// <summary>The item alone, no longer of its Inbox group.</summary>
    private async Task<IReadOnlyList<InboxItem>> TakeOutAsync(long itemId, CancellationToken cancellationToken)
    {
        InboxItem item = await FindAsync(itemId, cancellationToken);
        item.LeaveGroup();
        return [item];
    }

    /// <summary>The item and those of its Inbox group that are no newer and put away as it is, if it is, which take no more arrivals.</summary>
    private async Task<IReadOnlyList<InboxItem>> CloseGroupAsync(long itemId, CancellationToken cancellationToken)
    {
        InboxItem shown = await FindAsync(itemId, cancellationToken);
        if (shown.GroupKey is null)
            return [shown];

        List<InboxItem> together = await db.InboxItems
            .Where(item => item.RecipientId == shown.RecipientId && item.GroupKey == shown.GroupKey && item.GroupNumber == shown.GroupNumber
                           && item.ArchivedAt == shown.ArchivedAt && item.SnoozedUntil == shown.SnoozedUntil
                           && (item.CreatedAt < shown.CreatedAt || item.CreatedAt == shown.CreatedAt && item.Id <= shown.Id))
            .ToListAsync(cancellationToken);
        foreach (InboxItem item in together)
            item.CloseGroup();

        return together;
    }

    private async Task MarkSeenAsync(IQueryable<InboxItem> listed, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        foreach (InboxItem item in await listed.Where(item => item.SeenAt == null).ToListAsync(cancellationToken))
            item.MarkSeen(now);

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The items the caller may read, archived and snoozed ones too.</summary>
    private async Task<IQueryable<InboxItem>> OwnAsync(CancellationToken cancellationToken) => items.ReadableBy(await visibility.GetScopeAsync(cancellationToken));

    private IQueryable<InboxItem> ListedIn(IQueryable<InboxItem> own)
    {
        DateTimeOffset now = clock.GetUtcNow();
        return own.Where(item => item.ArchivedAt == null && (item.SnoozedUntil == null || item.SnoozedUntil <= now));
    }

    private async Task<InboxItem> FindAsync(long itemId, CancellationToken cancellationToken) =>
        await (await OwnAsync(cancellationToken)).SingleOrDefaultAsync(item => item.Id == itemId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownInboxItem);
}
