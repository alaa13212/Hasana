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
        Dictionary<InboxQueue, int> counts = await listed.Where(item => item.SeenAt == null).GroupBy(item => item.Queue)
            .Select(group => new { Queue = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Queue, group => group.Count, cancellationToken);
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
        InboxItem item = await FindAsync(form.ItemId, cancellationToken);
        item.Snooze(clock.GetUtcNow(), form.Period);
        await jobs.EnqueueAtAsync(new SnoozeEnd(item.Id), item.SnoozedUntil!.Value, cancellationToken);
    }

    public async Task ArchiveAsync(long itemId, CancellationToken cancellationToken)
    {
        InboxItem item = await FindAsync(itemId, cancellationToken);
        item.Archive(clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RestoreAsync(long itemId, CancellationToken cancellationToken)
    {
        InboxItem item = await FindAsync(itemId, cancellationToken);
        item.Restore();
        await db.SaveChangesAsync(cancellationToken);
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
