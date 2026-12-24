namespace Hasana.Application.Rules;

/// <summary>The newest runs of a Rule, the newest first.</summary>
/// <param name="Total">How many runs there are, those left out too.</param>
public sealed record RuleRunList(int Total, IReadOnlyList<RuleRunView> Runs);
