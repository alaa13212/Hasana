namespace Hasana.Infrastructure.Push;

/// <summary>What became of a message handed to a push service, and the pause the service asked for, if any.</summary>
internal readonly record struct PushOutcome(PushResult Result, TimeSpan? RetryAfter = null);
