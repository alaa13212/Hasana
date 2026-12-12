namespace Hasana.Domain.Reviews;

/// <summary>
///     How a round starts: who asks, when, whether earlier Approves still count on it, and whether it starts already ended, as that of a
///     deliverable added to a withdrawn review does.
/// </summary>
public readonly record struct RoundStart(long AuthorId, DateTimeOffset At, bool ShouldKeepApprovals, bool IsEnded = false);
