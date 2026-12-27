using Hasana.Domain.Inbox;

namespace Hasana.Application.Inbox;

/// <summary>A queue of the Inbox with how many are new, an Inbox group counting as one.</summary>
public sealed record InboxQueueSummary(InboxQueue Queue, int NewCount)
{
    /// <summary>The queue with <paramref name="newCount" /> new.</summary>
    public InboxQueueSummary WithNew(int newCount) => this with { NewCount = newCount };

    /// <summary>Every queue of the Inbox, in order, with its count from <paramref name="newCounts" />; a queue missing from it has no new items.</summary>
    public static IReadOnlyList<InboxQueueSummary> ListOf(IReadOnlyDictionary<InboxQueue, int> newCounts) =>
        Enum.GetValues<InboxQueue>().Select(queue => new InboxQueueSummary(queue, newCounts.GetValueOrDefault(queue))).ToList();
}
