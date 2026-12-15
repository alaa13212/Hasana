using Hasana.Application.Deletion;
using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Deletion;

/// <summary>Removes deleted items for good.</summary>
internal interface IPurges
{
    /// <summary>Removes the item and what belongs to it; refuses with <see cref="Refusal.UnknownDeletedItem" /> unless it is deleted with a row of its own.</summary>
    Task PurgeAsync(DeletedItemForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Removes everything deleted more than <see cref="Domain.Deletion.DeletionRetention.DAYS" /> days ago, one item at a time, and goes on past an item it cannot remove;
    ///     the items it could not remove.
    /// </summary>
    Task<IReadOnlyList<PurgeFailure>> PurgeExpiredAsync(CancellationToken cancellationToken);
}
