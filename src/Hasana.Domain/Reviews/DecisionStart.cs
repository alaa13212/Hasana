namespace Hasana.Domain.Reviews;

/// <summary>How a round of a Decision request starts: who asks and when.</summary>
public readonly record struct DecisionStart(long AuthorId, DateTimeOffset At);
