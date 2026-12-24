namespace Hasana.Infrastructure.Push;

/// <summary>Words the message for Inbox items as their recipient may read them now.</summary>
internal interface IPushMessages
{
    /// <summary>
    ///     One message for the items with <paramref name="itemIds" />, of one person and, when several, about one task: the sentence of what asks most, how many more there are and
    ///     the start of the words behind it. It leaves out an item that was seen, archived or snoozed, one the person chose not to get or may no longer read, and one whose request
    ///     no longer waits; null when none is left or the person was deactivated.
    /// </summary>
    Task<PushMessage?> TryComposeAsync(IReadOnlyList<long> itemIds, CancellationToken cancellationToken);
}
