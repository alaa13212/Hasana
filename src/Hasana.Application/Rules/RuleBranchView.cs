using Hasana.Application.Agents;
using Hasana.Application.Extensions;
using Hasana.Application.Filtering;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>A Branch of a Rule with the tasks that take it and what they get.</summary>
/// <param name="Position">Where the Branch stands in the whole Rule read from the top, those within others included, counting from 1.</param>
/// <param name="Conditions">The filter a task must pass; null for Otherwise.</param>
public sealed record RuleBranchView(int Position, bool IsOtherwise, FilterGroup? Conditions, IReadOnlyList<RuleEffect> Actions, IReadOnlyList<RuleBranchView> Branches) : IRuleBranch<RuleEffect, RuleBranchView>
{
    /// <summary>The Branches of the Rule of <paramref name="place" /> right within the one at its position, or right in the Rule for null.</summary>
    public static IReadOnlyList<RuleBranchView> ListIn((Rule Rule, int? Position) place, RuleReadout readout) => place.Rule.BranchesIn(place.Position)
        .Select(branch => new RuleBranchView(branch.Position, branch.ConditionsText is null, readout.Filters.OfBranches.GetValueOrDefault(branch.Position), readout.ActionsOf(place.Rule, branch.Position),
            ListIn((place.Rule, branch.Position), readout))).ToList();

    /// <summary>This as an agent reads it, whose person knows what it names by <paramref name="names" />, with <paramref name="namedComments" /> for its comments.</summary>
    public RuleBranchView ForAgent(IReadOnlyList<AgentRuleName> names, IReadOnlyDictionary<string, string> namedComments) => this with
    {
        Actions = Actions.Select(action => action.ForAgent(names, namedComments)).ToList(),
        Branches = Branches.Select(branch => branch.ForAgent(names, namedComments)).ToList(),
    };
}
