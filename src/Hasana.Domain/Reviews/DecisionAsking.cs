namespace Hasana.Domain.Reviews;

/// <summary>Asking a Decision request or asking it again after revision.</summary>
public readonly record struct DecisionAsking(DecisionTerms Terms, DecisionStart Start, bool IsRequired);
