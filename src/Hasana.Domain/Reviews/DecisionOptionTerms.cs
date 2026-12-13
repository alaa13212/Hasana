namespace Hasana.Domain.Reviews;

/// <summary>What an Author says of one option: its name and its trade-off.</summary>
public readonly record struct DecisionOptionTerms(string Name, string TradeOff);
