namespace Hasana.Infrastructure.Push;

/// <summary>What became of a message handed to a push service, the pause the service asked for, if any, and the reason of its trouble.</summary>
internal readonly record struct PushOutcome(PushResult Result, TimeSpan? RetryAfter = null, string? Reason = null);
