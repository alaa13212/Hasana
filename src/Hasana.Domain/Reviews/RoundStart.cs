namespace Hasana.Domain.Reviews;

/// <summary>
///     How a round starts: who asks, when, whether earlier Approves still count on it, and whether it starts already ended.
/// </summary>
public readonly record struct RoundStart(long AuthorId, DateTimeOffset At, bool ShouldKeepApprovals, bool IsEnded = false, ReviewDue Due = default);
