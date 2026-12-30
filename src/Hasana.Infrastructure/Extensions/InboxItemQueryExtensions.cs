using System.Linq.Expressions;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.Inbox;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Queries of Inbox items.</summary>
internal static class InboxItemQueryExtensions
{
    /// <summary>Those of <paramref name="items" /> that the Inbox lists at <paramref name="now" />: neither archived nor snoozed.</summary>
    public static IQueryable<InboxItem> ListedAt(this IQueryable<InboxItem> items, DateTimeOffset now) => items.Where(item => item.ArchivedAt == null).Where(InboxItem.SnoozedAt(now).Not());

    /// <summary>How many rows of <paramref name="listed" /> are New in each queue that has any; an Inbox group counts once.</summary>
    public static Task<Dictionary<InboxQueue, int>> CountNewAsync(this IQueryable<InboxItem> listed, CancellationToken cancellationToken) => listed.Where(item => item.SeenAt == null)
        .Select(item => new { item.Queue, item.GroupKey, item.GroupNumber, LoneId = item.GroupKey == null ? item.Id : 0 }).Distinct().GroupBy(row => row.Queue)
        .Select(queue => new { Queue = queue.Key, Count = queue.Count() })
        .ToDictionaryAsync(queue => queue.Queue, queue => queue.Count, cancellationToken);

    /// <summary>The items kept behind one in the Inbox that no Notice channel has left to send, but for those behind an arrival, which take its place when it is taken back.</summary>
    public static IQueryable<InboxItem> InboxItemsDoneBehind(this HasanaDbContext db) =>
        db.InboxItems.Where(item => item.InFrontId != null && !NoticeFacts.ARRIVALS.Contains(item.InFront!.Kind) && !db.NoticeDeliveries.Any(delivery => delivery.InboxItemId == item.InFrontId));

    /// <summary>Deletes the deliveries that <paramref name="dropped" /> picks, and what was kept behind their Inbox items once no delivery of those is left.</summary>
    public static async Task DropDeliveriesAsync(this HasanaDbContext db, Expression<Func<NoticeDelivery, bool>> dropped, CancellationToken cancellationToken)
    {
        if (await db.NoticeDeliveries.Where(dropped).ExecuteDeleteAsync(cancellationToken) > 0)
            await db.InboxItemsDoneBehind().ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>
    ///     As <see cref="DbContextExtensions.ChangeHoldingAsync" />, holding <paramref name="items" />, all of one recipient, with the Inbox groups they are in, in the order of their ids,
    ///     as <see cref="HoldInboxGroupsAsync" /> does.
    /// </summary>
    public static Task ChangeHoldingInboxItemsAsync(this HasanaDbContext db, IReadOnlyCollection<InboxItem> items, Func<Task> change)
    {
        long recipientId = items.First().RecipientId;
        long[] ids = items.Select(item => item.Id).ToArray();
        string[] groupKeys = items.Select(item => item.GroupKey).OfType<string>().Distinct().ToArray();
        return db.ChangeHoldingAsync(
            $"SELECT 1 FROM inbox_items WHERE recipient_id = {recipientId} AND (id = ANY({ids}) OR group_key = ANY({groupKeys})) ORDER BY id FOR NO KEY UPDATE", change);
    }

    /// <summary>Holds the items <paramref name="told" /> names until the open transaction ends, in the order of their ids.</summary>
    public static Task HoldInboxGroupsAsync(this HasanaDbContext db, ToldGroups told, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"""
             SELECT 1 FROM inbox_items
             WHERE recipient_id = ANY({told.RecipientIds}) AND group_key = ANY({told.GroupKeys}) OR cause_id = {told.Earlier.CauseId ?? Guid.Empty} AND task_id = ANY({told.Earlier.TaskIds}) OR id = ANY({told.ReplacedIds})
             ORDER BY id FOR NO KEY UPDATE
             """,
            cancellationToken);

    /// <summary>Holds the items with <paramref name="ids" /> until the open transaction ends, in their order.</summary>
    public static Task HoldInboxItemsAsync(this HasanaDbContext db, long[] ids, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM inbox_items WHERE id = ANY({ids}) ORDER BY id FOR NO KEY UPDATE", cancellationToken);

    /// <summary>What the words of <paramref name="items" /> may name in <paramref name="reading" />: of the Rules and Forms they name, those the reader may know, in a message that leaves Hasana only those everybody may.</summary>
    public static async Task<KnownNames> ReadKnownNamesAsync(this HasanaDbContext db, InboxReading reading, IReadOnlyCollection<InboxItem> items, CancellationToken cancellationToken)
    {
        IReadOnlySet<long> rules = await db.ReadKnownRulesAsync(reading.Scope, items.Select(item => item.RuleId), cancellationToken);
        long[] formIds = items.Select(item => item.FormId).OfType<long>().Distinct().ToArray();
        Expression<Func<Form, bool>> isKnown = reading.Hidden.IsEveryNameShown ? Form.IsNamedTo(reading.Scope) : ReadScope.ANYBODY.Projects.Of((Form form) => form.Project);
        List<long> forms = formIds.Length == 0 ? [] : await db.Forms.Where(isKnown).Where(form => formIds.Contains(form.Id)).Select(form => form.Id).ToListAsync(cancellationToken);
        return new KnownNames(rules.Except(reading.Hidden.RuleIds).ToHashSet(), forms.ToHashSet());
    }
}
