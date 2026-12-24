using Hasana.Application.Refusals;
using Hasana.Domain.Inbox;
using Hasana.RemoteService;

namespace Hasana.Application.Inbox;

[RemoteService]
public interface IInboxService
{
    /// <summary>Every queue of the caller's Inbox with how many of its items are new, in queue order.</summary>
    Task<IReadOnlyList<InboxQueueSummary>> GetQueuesAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     The caller's items in a queue, newest first, leaving out archived and snoozed items and those about a task the caller
    ///     may no longer read.
    /// </summary>
    Task<IReadOnlyList<InboxItemView>> GetItemsAsync(InboxQueue queue, CancellationToken cancellationToken);

    /// <summary>The caller's snoozed items of every queue, the first to come back first, under the same reading rule as <see cref="GetItemsAsync" />.</summary>
    Task<IReadOnlyList<InboxItemView>> GetSnoozedAsync(CancellationToken cancellationToken);

    /// <summary>The caller's archived items of every queue, the last archived first, under the same reading rule as <see cref="GetItemsAsync" />.</summary>
    Task<IReadOnlyList<InboxItemView>> GetArchivedAsync(CancellationToken cancellationToken);

    /// <summary>Marks every item the caller has in a queue as seen.</summary>
    Task MarkQueueSeenAsync(InboxQueue queue, CancellationToken cancellationToken);

    /// <summary>Marks one of the caller's items as seen. Refuses with <see cref="Refusal.UnknownInboxItem" />.</summary>
    Task MarkSeenAsync(long itemId, CancellationToken cancellationToken);

    /// <summary>Marks those of the items with <paramref name="itemIds" /> as seen that are the caller's to read, leaving out any other.</summary>
    Task MarkItemsSeenAsync(long[] itemIds, CancellationToken cancellationToken);

    /// <summary>Puts one of the caller's items away for a while; it comes back as new. Refuses with <see cref="Refusal.UnknownInboxItem" />.</summary>
    Task SnoozeAsync(SnoozeInboxItemForm form, CancellationToken cancellationToken);

    /// <summary>Archives one of the caller's items. Refuses with <see cref="Refusal.UnknownInboxItem" />.</summary>
    Task ArchiveAsync(long itemId, CancellationToken cancellationToken);

    /// <summary>Puts one of the caller's snoozed or archived items back in its queue. Refuses with <see cref="Refusal.UnknownInboxItem" />.</summary>
    Task RestoreAsync(long itemId, CancellationToken cancellationToken);
}
