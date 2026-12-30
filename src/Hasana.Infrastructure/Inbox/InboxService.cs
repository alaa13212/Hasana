using Hasana.Application.Inbox;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class InboxService(HasanaDbContext db, IVisibility visibility, IInboxItemReader items, IRichText richText, IJobQueue jobs, ICurrentSession session, TimeProvider clock) : IInboxService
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
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await items.ReadAsync(InboxReading.OfInbox(scope), items.ReadableBy(scope).Where(InboxItem.SnoozedAt(clock.GetUtcNow())).OrderBy(item => item.SnoozedUntil).ThenBy(item => item.Id), cancellationToken);
    }

    public async Task<IReadOnlyList<InboxItemView>> GetArchivedAsync(CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await items.ReadAsync(InboxReading.OfInbox(scope), items.ReadableBy(scope).Where(item => item.ArchivedAt != null).OrderByDescending(item => item.ArchivedAt).ThenByDescending(item => item.Id), cancellationToken);
    }

    public async Task<ReplacedText> GetReplacedTextAsync(long itemId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<InboxItem> told = items.ReadableBy(scope).Where(item => item.Id == itemId && item.ReplacedDescriptionId != null);
        InboxItemView view = (await items.ReadAsync(InboxReading.OfInbox(scope), told, cancellationToken)).SingleOrDefault() ?? throw new RefusedException(Refusal.UnknownInboxItem);
        ReplacedDescription replaced = await db.ReplacedDescriptions.AsNoTracking().Include(change => change.TaskRevision).Include(change => change.ProjectRevision).Include(change => change.GoalRevision).Include(change => change.TemplateChange)
            .SingleAsync(change => told.Any(item => item.ReplacedDescriptionId == change.Id), cancellationToken);
        return ReplacedText.From(view, await DescriptionDiffer.ChangesOfAsync(replaced.Revision, richText, cancellationToken));
    }

    public async Task MarkQueueSeenAsync(InboxQueue queue, CancellationToken cancellationToken) =>
        await MarkSeenAsync(ListedIn(await OwnAsync(cancellationToken)).Where(item => item.Queue == queue), cancellationToken);

    public async Task MarkItemsSeenAsync(long[] itemIds, CancellationToken cancellationToken) =>
        await MarkSeenAsync((await OwnAsync(cancellationToken)).Where(item => itemIds.Contains(item.Id)), cancellationToken);

    public async Task MarkSeenAsync(long itemId, CancellationToken cancellationToken) => await MarkSeenAsync([await FindAsync(itemId, cancellationToken)], cancellationToken);

    public Task SnoozeRowsAsync(SnoozeInboxRowsForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return ChangeRowsAsync(form.Rows, together => SnoozeAsync(together, form.Period, cancellationToken), cancellationToken);
    }

    public Task ArchiveRowsAsync(InboxRowsForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return ChangeRowsAsync(form.Rows, together => ArchiveAsync(together, cancellationToken), cancellationToken);
    }

    public Task RestoreRowsAsync(InboxRowsForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return ChangeRowsAsync(form.Rows, together => RestoreAsync(together, cancellationToken), cancellationToken);
    }

    private async Task SnoozeAsync(IReadOnlyList<InboxItem> together, SnoozePeriod period, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        foreach (InboxItem item in together)
            item.Snooze(now, period);

        await jobs.EnqueueAtAsync(new SnoozeEnd(together[0].RecipientId, together[0].SnoozedUntil!.Value), together[0].SnoozedUntil!.Value, cancellationToken);
    }

    private async Task ArchiveAsync(IReadOnlyList<InboxItem> together, CancellationToken cancellationToken)
    {
        if (session.IsAgent)
            await RequireAnsweredAsync(together, cancellationToken);

        DateTimeOffset now = clock.GetUtcNow();
        foreach (InboxItem item in together)
            item.Archive(now);

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Refuses while one of <paramref name="together" /> waits for the caller's own verdict, decision, Wizard round answers or answer to an Access request.</summary>
    private async Task RequireAnsweredAsync(IReadOnlyList<InboxItem> together, CancellationToken cancellationToken)
    {
        long[] itemIds = together.Select(item => item.Id).ToArray();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        if ((await items.ReadAsync(InboxReading.OfInbox(scope), items.ReadableBy(scope).Where(item => itemIds.Contains(item.Id)), cancellationToken)).Any(item => item.IsWaitingForAnswer))
            throw new RefusedException(Refusal.InboxItemWaitsForAnswer);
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

    /// <summary>
    ///     Makes <paramref name="change" /> to the items of <paramref name="rows" />: one alone leaves its Inbox group for good; one with its group takes along those of the group that are
    ///     no newer and put away as it is, if it is, and they become a group of their own that takes no arrivals. Refuses when an item a row names changes meanwhile, and leaves out others that do.
    /// </summary>
    private async Task ChangeRowsAsync(IReadOnlyList<InboxRowPick> rows, Func<IReadOnlyList<InboxItem>, Task> change, CancellationToken cancellationToken)
    {
        Dictionary<long, InboxItem> named = await FindAllAsync(rows.Select(row => row.ItemId).Distinct().ToArray(), cancellationToken);
        HashSet<long> aloneIds = rows.Where(row => !row.IsGroup).Select(row => row.ItemId).ToHashSet();
        List<InboxItem> grouped = await ReadGroupsAsync(named.Keys.Where(id => !aloneIds.Contains(id)).ToArray(), cancellationToken);
        List<InboxItem> shown = named.Values.Concat(grouped).DistinctBy(item => item.Id).ToList();
        await ChangeShownAsync(shown, async standing =>
        {
            if (named.Keys.Except(standing.Select(item => item.Id)).Any())
                throw new RefusedException(Refusal.InboxItemChangedSince);

            Dictionary<string, int> last = await ReadLastNumbersAsync(standing, cancellationToken);
            foreach (InboxItem item in standing.Where(item => aloneIds.Contains(item.Id)))
                item.LeaveGroup();

            foreach (IGrouping<(string GroupKey, int GroupNumber), InboxItem> group in standing.Where(item => item.GroupKey is not null).GroupBy(item => (item.GroupKey!, item.GroupNumber)).ToList())
            {
                last[group.Key.GroupKey]++;
                foreach (InboxItem item in group)
                    item.MoveToClosedGroup(last[group.Key.GroupKey]);
            }

            await change(standing);
        }, cancellationToken);
    }

    /// <summary>The caller's items in the Inbox groups of those with <paramref name="leadIds" /> that are no newer than the one of them in their group and put away as it is, if it is.</summary>
    private async Task<List<InboxItem>> ReadGroupsAsync(long[] leadIds, CancellationToken cancellationToken) =>
        await (await OwnAsync(cancellationToken)).AsNoTracking()
            .Where(item => db.InboxItems.Any(lead => leadIds.Contains(lead.Id) && lead.GroupKey != null && item.RecipientId == lead.RecipientId && item.GroupKey == lead.GroupKey
                                                     && item.GroupNumber == lead.GroupNumber && item.ArchivedAt == lead.ArchivedAt && item.SnoozedUntil == lead.SnoozedUntil
                                                     && (item.CreatedAt < lead.CreatedAt || (item.CreatedAt == lead.CreatedAt && item.Id <= lead.Id))))
            .ToListAsync(cancellationToken);

    /// <summary>The highest number an Inbox group has under each key of <paramref name="held" />.</summary>
    private async Task<Dictionary<string, int>> ReadLastNumbersAsync(IReadOnlyList<InboxItem> held, CancellationToken cancellationToken)
    {
        long recipientId = held[0].RecipientId;
        string[] keys = held.Select(item => item.GroupKey).OfType<string>().Distinct().ToArray();
        return await db.InboxItems.Where(item => item.RecipientId == recipientId && item.GroupKey != null && keys.Contains(item.GroupKey)).GroupBy(item => item.GroupKey!)
            .Select(group => new { group.Key, Last = group.Max(item => item.GroupNumber) }).ToDictionaryAsync(group => group.Key, group => group.Last, cancellationToken);
    }

    /// <summary>Makes <paramref name="change" /> to those of <paramref name="shown" />, the caller's items as read before, that still stand as they were read, holding them with their Inbox groups.</summary>
    private async Task ChangeShownAsync(IReadOnlyList<InboxItem> shown, Func<IReadOnlyList<InboxItem>, Task> change, CancellationToken cancellationToken)
    {
        if (shown.Count == 0)
            return;

        Dictionary<long, InboxItem> earlier = shown.ToDictionary(item => item.Id);
        long[] itemIds = earlier.Keys.ToArray();
        await db.ChangeHoldingInboxItemsAsync(shown, async () =>
        {
            List<InboxItem> held = await db.InboxItems.Where(item => itemIds.Contains(item.Id)).ToListAsync(cancellationToken);
            await change(held.Where(item => item.StandsAs(earlier[item.Id])).ToList());
        });
    }

    /// <summary>The items the caller may read, archived and snoozed ones too.</summary>
    private async Task<IQueryable<InboxItem>> OwnAsync(CancellationToken cancellationToken) => items.ReadableBy(await visibility.GetScopeAsync(cancellationToken));

    private IQueryable<InboxItem> ListedIn(IQueryable<InboxItem> own) => own.Where(item => item.ArchivedAt == null).Where(InboxItem.SnoozedAt(clock.GetUtcNow()).Not());

    /// <summary>One of the caller's items as it stands now, not to be changed.</summary>
    private async Task<InboxItem> FindAsync(long itemId, CancellationToken cancellationToken) => (await FindAllAsync([itemId], cancellationToken))[itemId];

    /// <summary>The caller's items with <paramref name="itemIds" /> as they stand now, by id, not to be changed; refuses when one is not theirs to read.</summary>
    private async Task<Dictionary<long, InboxItem>> FindAllAsync(long[] itemIds, CancellationToken cancellationToken)
    {
        Dictionary<long, InboxItem> found = await (await OwnAsync(cancellationToken)).AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        return found.Count == itemIds.Length ? found : throw new RefusedException(Refusal.UnknownInboxItem);
    }
}
