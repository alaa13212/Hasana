using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Finds what notices name that not everyone in the workspace may read.</summary>
internal interface IPrivateNamesReader
{
    /// <summary>What of <paramref name="items" /> not everyone in the workspace may read, a deleted goal and any Asana project among it.</summary>
    Task<PrivateNames> ReadAsync(IReadOnlyCollection<InboxItem> items, CancellationToken cancellationToken);
}
