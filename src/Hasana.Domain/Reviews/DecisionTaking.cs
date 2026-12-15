namespace Hasana.Domain.Reviews;

/// <summary>Taking a decision on a waiting Decision request, and when.</summary>
public readonly record struct DecisionTaking(DecisionAttempt Attempt, DateTimeOffset At);
