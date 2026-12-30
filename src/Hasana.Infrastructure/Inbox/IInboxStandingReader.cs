using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Finds what Inbox items ask and where that stands now.</summary>
internal interface IInboxStandingReader
{
    /// <summary>What each of <paramref name="items" />, read with their tasks and Rules, asks of the person with <paramref name="personId" />, by the item's id.</summary>
    Task<IReadOnlyDictionary<long, AskedStanding>> ReadAsync(long personId, IReadOnlyList<InboxItem> items, CancellationToken cancellationToken);
}
