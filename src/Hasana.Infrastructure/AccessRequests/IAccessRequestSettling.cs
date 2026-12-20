using Hasana.Domain.AccessRequests;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.AccessRequests;

/// <summary>Closes Access requests that are no longer needed, and tells whether a reader may read an item asked for.</summary>
internal interface IAccessRequestSettling
{
    /// <summary>
    ///     Closes, as no longer needed, the open Access requests the person with <paramref name="recipientId" /> was told of whose requester may now read
    ///     the item, and makes their Inbox items stop being new for everyone told of them.
    /// </summary>
    Task SettleAsync(long recipientId, CancellationToken cancellationToken);

    /// <summary>Whether the reader with <paramref name="scope" /> may read <paramref name="item" />.</summary>
    Task<bool> MayReadAsync(ReadScope scope, AccessItem item, CancellationToken cancellationToken);
}
