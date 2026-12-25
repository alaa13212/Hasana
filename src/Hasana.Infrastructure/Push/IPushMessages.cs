namespace Hasana.Infrastructure.Push;

/// <summary>Words the message for Inbox items as their recipient may read them now.</summary>
internal interface IPushMessages
{
    /// <summary>
    ///     One message for the items with <paramref name="itemIds" />, of one person and, when several, about one task: the sentence of what asks most, how many more there are and
    ///     the start of its words. Each stands for its change, told as the kind that asks most among those the person chose to get, may still read and whose request still waits.
    ///     It leaves out an item that was seen, archived or snoozed and one whose change has no such kind; null when none is left or the person was deactivated.
    /// </summary>
    Task<PushMessage?> TryComposeAsync(IReadOnlyList<long> itemIds, CancellationToken cancellationToken);
}
