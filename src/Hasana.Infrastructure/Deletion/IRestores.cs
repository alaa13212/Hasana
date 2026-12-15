using Hasana.Application.Deletion;
using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Deletion;

/// <summary>Brings deleted items back.</summary>
internal interface IRestores
{
    /// <summary>
    ///     Brings the item back with what went with it; refuses with <see cref="Refusal.UnknownDeletedItem" /> unless it is deleted with a row of its own,
    ///     and with <see cref="Refusal.DeletedWithin" /> while the project or task it belongs to is deleted.
    /// </summary>
    Task RestoreAsync(DeletedItemForm form, CancellationToken cancellationToken);
}
