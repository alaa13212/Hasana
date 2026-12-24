namespace Hasana.Application.Rules;

/// <summary>What a count of the open tasks a Rule would be about found.</summary>
/// <param name="Count">How many the caller may read; null when a condition names something that is gone or the caller may not read.</param>
public sealed record RuleMatches(int? Count);
