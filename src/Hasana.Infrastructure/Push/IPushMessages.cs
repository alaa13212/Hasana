namespace Hasana.Infrastructure.Push;

/// <summary>Words the message for an Inbox item as its recipient may read it now.</summary>
internal interface IPushMessages
{
    /// <summary>The message for the item with <paramref name="itemId" />; null when it was seen, archived or snoozed, when what it asks no longer waits, and when its recipient was deactivated or may no longer read it.</summary>
    Task<PushMessage?> TryComposeAsync(long itemId, CancellationToken cancellationToken);
}
