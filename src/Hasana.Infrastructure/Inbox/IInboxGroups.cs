using Hasana.Application.Inbox;
using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Puts what people are told into their Inbox groups.</summary>
internal interface IInboxGroups
{
    /// <summary>The keys of the Inbox groups that those of <paramref name="told" /> that can group belong in.</summary>
    Task<IReadOnlyDictionary<PersonalNotice, InboxGroupKey>> ReadKeysAsync(IReadOnlyList<PersonalNotice> told, CancellationToken cancellationToken);

    /// <summary>
    ///     Puts the items of <paramref name="delivered" /> that have one of <paramref name="keys" /> in the groups of their recipients that are still New, else in new ones; a notice about a task its group
    ///     tells of already comes back in the item that does. The items of those groups must be held, as <see cref="ToldGroups" /> names them.
    /// </summary>
    Task<IReadOnlyList<DeliveredNotice>> PlaceAsync(IReadOnlyList<DeliveredNotice> delivered, IReadOnlyDictionary<PersonalNotice, InboxGroupKey> keys, CancellationToken cancellationToken);
}
