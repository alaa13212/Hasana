namespace Hasana.Infrastructure.Inbox;

/// <summary>A queued end of an Inbox item's snooze.</summary>
internal sealed record SnoozeEnd(long ItemId);
