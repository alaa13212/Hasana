namespace Hasana.Domain.Reviews;

/// <summary>Changing an open Decision request's terms or whether it is required, and when.</summary>
public readonly record struct DecisionChange(DecisionTerms Terms, bool IsRequired, DateTimeOffset At);
