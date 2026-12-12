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

    /// <summary>Marks every item the caller has in a queue as seen.</summary>
    Task MarkQueueSeenAsync(InboxQueue queue, CancellationToken cancellationToken);

    /// <summary>Puts one of the caller's items away for a while; it comes back as new. Refuses with <see cref="Refusal.UnknownInboxItem" />.</summary>
    Task SnoozeAsync(SnoozeInboxItemForm form, CancellationToken cancellationToken);

    /// <summary>Archives one of the caller's items. Refuses with <see cref="Refusal.UnknownInboxItem" />.</summary>
    Task ArchiveAsync(long itemId, CancellationToken cancellationToken);
}
