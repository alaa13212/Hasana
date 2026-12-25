using Hasana.Application.Refusals;
using Hasana.Domain.Inbox;
using Hasana.RemoteService;

namespace Hasana.Application.Inbox;

[RemoteService]
public interface IInboxService
{
    /// <summary>Every queue of the caller's Inbox with how many are new, an Inbox group counting as one, in queue order.</summary>
    Task<IReadOnlyList<InboxQueueSummary>> GetQueuesAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     The caller's items in a queue, newest first, leaving out archived and snoozed items and those about a task the caller
    ///     may no longer read; those of one Inbox group say so.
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

    /// <summary>Puts one of the caller's items away for a while, out of its Inbox group for good; it comes back as new. Refuses with <see cref="Refusal.UnknownInboxItem" />.</summary>
    Task SnoozeAsync(SnoozeInboxItemForm form, CancellationToken cancellationToken);

    /// <summary>Archives one of the caller's items, out of its Inbox group for good. Refuses with <see cref="Refusal.UnknownInboxItem" />.</summary>
    Task ArchiveAsync(long itemId, CancellationToken cancellationToken);

    /// <summary>Puts one of the caller's snoozed or archived items back in its queue, out of its Inbox group for good. Refuses with <see cref="Refusal.UnknownInboxItem" />.</summary>
    Task RestoreAsync(long itemId, CancellationToken cancellationToken);

    /// <summary>
    ///     Puts away for a while the caller's item and those beside it in its Inbox group that are no newer; they come back as one group and as new. Refuses with
    ///     <see cref="Refusal.UnknownInboxItem" />.
    /// </summary>
    Task SnoozeGroupAsync(SnoozeInboxItemForm form, CancellationToken cancellationToken);

    /// <summary>Archives the caller's item and those beside it in its Inbox group that are no newer. Refuses with <see cref="Refusal.UnknownInboxItem" />.</summary>
    Task ArchiveGroupAsync(long itemId, CancellationToken cancellationToken);

    /// <summary>Puts the caller's item and those put away with it in its Inbox group back in their queue, as one group. Refuses with <see cref="Refusal.UnknownInboxItem" />.</summary>
    Task RestoreGroupAsync(long itemId, CancellationToken cancellationToken);

    /// <summary>
    ///     Puts away for a while the caller's rows picked together, each as <see cref="SnoozeAsync" /> or <see cref="SnoozeGroupAsync" /> does, or none of them. Refuses with
    ///     <see cref="Refusal.UnknownInboxItem" /> and, for more than a Selection holds, with <see cref="Refusal.TooManySelected" />.
    /// </summary>
    Task SnoozeRowsAsync(SnoozeInboxRowsForm form, CancellationToken cancellationToken);

    /// <summary>Archives the caller's rows picked together, each as <see cref="ArchiveAsync" /> or <see cref="ArchiveGroupAsync" /> does, or none of them; refuses as <see cref="SnoozeRowsAsync" /> does.</summary>
    Task ArchiveRowsAsync(InboxRowsForm form, CancellationToken cancellationToken);

    /// <summary>Puts the caller's rows picked together back, each as <see cref="RestoreAsync" /> or <see cref="RestoreGroupAsync" /> does, or none of them; refuses as <see cref="SnoozeRowsAsync" /> does.</summary>
    Task RestoreRowsAsync(InboxRowsForm form, CancellationToken cancellationToken);
}
