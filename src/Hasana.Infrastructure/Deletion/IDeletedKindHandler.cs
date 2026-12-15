using Hasana.Application.Deletion;
using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Deletion;

/// <summary>What the deleted list, restoring and purging do for one kind of deleted item.</summary>
internal interface IDeletedKindHandler
{
    /// <summary>The kind of item this handles.</summary>
    DeletedKind Kind { get; }

    /// <summary>Every deleted item of the kind that has a row of its own.</summary>
    Task<IReadOnlyList<DeletedItem>> ReadAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Brings the item back with what went with it; refuses with <see cref="Refusal.UnknownDeletedItem" /> unless it is deleted with a row of its own,
    ///     and with <see cref="Refusal.DeletedWithin" /> while what it belongs to is deleted.
    /// </summary>
    Task RestoreAsync(long id, CancellationToken cancellationToken);

    /// <summary>Removes the item and what belongs to it for good; false, and nothing removed, unless it still is deleted with a row of its own, by the moment the target names.</summary>
    Task<bool> PurgeAsync(PurgeTarget target, CancellationToken cancellationToken);

    /// <summary>The ids of the items with a row of their own deleted at or before <paramref name="cutOff" />.</summary>
    Task<IReadOnlyList<long>> ExpiredAsync(DateTimeOffset cutOff, CancellationToken cancellationToken);
}
