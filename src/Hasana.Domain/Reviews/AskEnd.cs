namespace Hasana.Domain.Reviews;

/// <summary>How and when an ask ended.</summary>
public readonly record struct AskEnd(AskEnding Ending, DateTimeOffset At);
