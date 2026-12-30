using Hasana.Application.Inbox;
using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Puts a notice in the place of the earlier Inbox items it succeeds, as <see cref="NoticeSuccession" /> says.</summary>
internal interface IReplacedItems
{
    /// <summary>The ids of the items outside the Archive that <paramref name="told" /> may take the place of, to be held before <see cref="PlaceAsync" />.</summary>
    Task<long[]> FindIdsAsync(IReadOnlyList<PersonalNotice> told, CancellationToken cancellationToken);

    /// <summary>
    ///     Of <paramref name="delivered" />, those no later one of them replaces, each in the newest item outside the Archive it takes the place of among those with <paramref name="heldIds" />;
    ///     the other items it replaces are deleted, and one that asks for more loses the Review rounds the notice takes over.
    /// </summary>
    Task<IReadOnlyList<DeliveredNotice>> PlaceAsync(IReadOnlyList<DeliveredNotice> delivered, long[] heldIds, CancellationToken cancellationToken);
}
