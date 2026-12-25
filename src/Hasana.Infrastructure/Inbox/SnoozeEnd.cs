namespace Hasana.Infrastructure.Inbox;

/// <summary>A queued end, at <paramref name="Until" />, of the snooze of one or more Inbox items of the person with <paramref name="RecipientId" />.</summary>
internal sealed record SnoozeEnd(long RecipientId, DateTimeOffset Until);
