using Hasana.Application.Filtering;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>The conditions of a Rule and of its Branches, read.</summary>
/// <param name="OnlyIf">What a task must pass for the Rule to run; null for none.</param>
/// <param name="OfBranches">What a task must pass to take each Branch, by its position; Otherwise is left out.</param>
public sealed record RuleFilters(FilterGroup? OnlyIf, IReadOnlyDictionary<int, FilterGroup> OfBranches)
{
    /// <summary>No conditions.</summary>
    public static readonly RuleFilters NONE = new(null, new Dictionary<int, FilterGroup>());

    /// <summary>Each filter there is.</summary>
    public IReadOnlyList<FilterGroup> All => [.. OnlyIf is null ? [] : new[] { OnlyIf }, .. OfBranches.OrderBy(branch => branch.Key).Select(branch => branch.Value)];

    /// <summary>The conditions <paramref name="rule" /> keeps.</summary>
    public static RuleFilters Of(Rule rule) => new(RuleFilter.Read(rule.ConditionsText),
        rule.Branches?.All.Where(branch => branch.ConditionsText is not null).ToDictionary(branch => branch.Position, branch => RuleFilter.Read(branch.ConditionsText)!) ?? new Dictionary<int, FilterGroup>());
}
