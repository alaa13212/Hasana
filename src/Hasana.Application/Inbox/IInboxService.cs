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

    /// <summary>What replaced the caller's words, by the item with <paramref name="itemId" /> that tells of it. Refuses with <see cref="Refusal.UnknownInboxItem" />, also once the caller may no longer read what the text belongs to.</summary>
    Task<ReplacedText> GetReplacedTextAsync(long itemId, CancellationToken cancellationToken);

    /// <summary>Marks every item the caller has in a queue as seen.</summary>
    Task MarkQueueSeenAsync(InboxQueue queue, CancellationToken cancellationToken);

    /// <summary>Marks one of the caller's items as seen. Refuses with <see cref="Refusal.UnknownInboxItem" />.</summary>
    Task MarkSeenAsync(long itemId, CancellationToken cancellationToken);

    /// <summary>Marks those of the items with <paramref name="itemIds" /> as seen that are the caller's to read, leaving out any other.</summary>
    Task MarkItemsSeenAsync(long[] itemIds, CancellationToken cancellationToken);

    /// <summary>
    ///     Puts the caller's rows away for a while, each as <see cref="InboxRowPick" /> tells, or none of them; they come back as new, but for an item dealt with meanwhile, which comes back seen. Refuses with
    ///     <see cref="Refusal.UnknownInboxItem" />, with <see cref="Refusal.InboxItemChangedSince" /> when an item a row names changes meanwhile and, for more rows than a Selection holds, with
    ///     <see cref="Refusal.TooManySelected" />.
    /// </summary>
    Task SnoozeRowsAsync(SnoozeInboxRowsForm form, CancellationToken cancellationToken);

    /// <summary>Archives the caller's rows, or none of them; refuses as <see cref="SnoozeRowsAsync" /> does, and an agent's call with <see cref="Refusal.InboxItemWaitsForAnswer" /> while one waits for the caller's own answer.</summary>
    Task ArchiveRowsAsync(InboxRowsForm form, CancellationToken cancellationToken);

    /// <summary>Puts the caller's snoozed or archived rows back in their queues, or none of them; refuses as <see cref="SnoozeRowsAsync" /> does.</summary>
    Task RestoreRowsAsync(InboxRowsForm form, CancellationToken cancellationToken);
}
