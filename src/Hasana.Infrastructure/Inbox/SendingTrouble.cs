namespace Hasana.Infrastructure.Inbox;

/// <summary>Why a message could not be taken now, and the pause the other end asked for, if any.</summary>
internal sealed record SendingTrouble(string Reason, TimeSpan? RetryAfter = null);
