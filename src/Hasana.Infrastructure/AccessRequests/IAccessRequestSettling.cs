using Hasana.Domain.AccessRequests;

namespace Hasana.Infrastructure.AccessRequests;

/// <summary>
///     Closes open Access requests as no longer needed at the moment their item becomes readable to the requester another way or goes away, or the requester is deactivated, and makes what
///     told of them stop being new for everyone told. Changes tracked rows, which the caller's save writes and whose save reaches the Inboxes and banners
///     showing them.
/// </summary>
internal interface IAccessRequestSettling
{
    /// <summary>Closes every open request for <paramref name="item" />, as it was made Public, which lets anyone read it, or is being deleted.</summary>
    Task SettleItemAsync(AccessItem item, CancellationToken cancellationToken);

    /// <summary>Closes the open request of the person with <paramref name="personId" /> for <paramref name="item" />, as they were made its member or, of a goal, its owner.</summary>
    Task SettleMemberAsync(long personId, AccessItem item, CancellationToken cancellationToken);

    /// <summary>Closes every open request of the person with <paramref name="personId" />, as they are being deactivated.</summary>
    Task SettleRequesterAsync(long personId, CancellationToken cancellationToken);

    /// <summary>Notes whose standing the save about to be made may grow: by a team membership it adds or changes, a workspace admin it names or a team it moves.</summary>
    void Note();

    /// <summary>Closes the open requests of the people noted for items they may now read. False when nobody was noted.</summary>
    Task<bool> SettleNotedAsync(CancellationToken cancellationToken);

    /// <summary>Forgets who was noted, for a save that failed.</summary>
    void Forget();
}
