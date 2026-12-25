namespace Hasana.Application.Rules;

/// <summary>The newest runs of a Rule, stopped ones included, the newest first.</summary>
/// <param name="Total">How many runs there are, those left out too.</param>
public sealed record RuleRunList(int Total, IReadOnlyList<RuleRunView> Runs)
{
    /// <summary>The names of the people and teams the actions of the runs name, and the start of their comments.</summary>
    public RuleChoices Names { get; init; } = RuleChoices.NONE;
}
