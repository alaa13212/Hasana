using Hasana.Application.Search;

namespace Hasana.Application.Rules;

/// <summary>The newest runs of a Rule, stopped ones included, the newest first, and how many there are in all.</summary>
/// <param name="Names">The names of the people and teams the actions of the runs name, and the start of their comments.</param>
/// <param name="ConditionNames">What the conditions of the Branches the tasks took name, as far as the reader may see it.</param>
public sealed record RuleRunList(int Total, IReadOnlyList<RuleRunView> Runs, RuleChoices Names, SearchNames ConditionNames);
