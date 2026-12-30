using System.Text.Json.Serialization;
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
    /// <summary>What tells the Branch from the others of its Rule through every save; left out where an agent reads it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Guid Id { get; init; }

    /// <summary>The Branches <paramref name="rule" /> ends in, each with those in it.</summary>
    public static IReadOnlyList<RuleBranchView> ListOf(Rule rule, RuleReadout readout) => ListIn(new Place(rule, null), readout);

    /// <summary>This as an agent reads it, whose person knows what it names by <paramref name="names" />, with <paramref name="namedComments" /> for its comments.</summary>
    public RuleBranchView ForAgent(IReadOnlyList<AgentRuleName> names, IReadOnlyDictionary<string, string> namedComments) => this with
    {
        Id = default,
        Actions = Actions.Select(action => action.ForAgent(names, namedComments)).ToList(),
        Branches = Branches.Select(branch => branch.ForAgent(names, namedComments)).ToList(),
    };

    private static IReadOnlyList<RuleBranchView> ListIn(Place place, RuleReadout readout) => place.Rule.BranchesIn(place.BranchPosition)
        .Select(branch => new RuleBranchView(branch.Position, branch.ConditionsText is null, readout.Filters.OfBranches.GetValueOrDefault(branch.Position), readout.ActionsOf(place.Rule, branch.Position),
            ListIn(place with { BranchPosition = branch.Position }, readout))
        {
            Id = branch.Id,
        }).ToList();

    /// <summary>What is right within a Branch of <paramref name="Rule" />, or right in the Rule for null.</summary>
    private readonly record struct Place(Rule Rule, int? BranchPosition);
}
