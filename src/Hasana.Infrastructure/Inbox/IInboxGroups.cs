using Hasana.Application.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Puts what people are told into their Inbox groups.</summary>
internal interface IInboxGroups
{
    /// <summary>
    ///     Puts the items of <paramref name="delivered" /> that can group in the groups of their recipients that are still New, else in new ones; a notice about a task its group
    ///     tells of already comes back in the item that does.
    /// </summary>
    Task<IReadOnlyList<DeliveredNotice>> PlaceAsync(IReadOnlyList<DeliveredNotice> delivered, CancellationToken cancellationToken);
}
