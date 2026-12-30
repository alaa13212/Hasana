using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>What is read beside a Rule.</summary>
/// <param name="Filters">The conditions of the Rule and its Branches, those that name something gone marked.</param>
/// <param name="Recent">What the Rule did lately; null for nothing.</param>
public readonly record struct RuleReadout(RuleFilters Filters, RecentRuns? Recent)
{
    /// <summary>What to show for each stored comment of the Rule's actions, with what it mentions named; null to show them as stored.</summary>
    public IReadOnlyDictionary<string, string>? NamedComments { get; init; }

    /// <summary>The part of a project template the Rule is read from, with who saved it last; null for a Rule of a project.</summary>
    public ProjectTemplatePart? Part { get; init; }

    /// <summary>What the Rule names and cannot use; null where that is not asked for.</summary>
    public IReadOnlyList<RuleFault>? Faults { get; init; }

    /// <summary>What the actions of <paramref name="rule" /> right within the Branch at <paramref name="branchPosition" />, or right in the Rule for null, do, in order.</summary>
    public IReadOnlyList<RuleEffect> ActionsOf(Rule rule, int? branchPosition)
    {
        IReadOnlyDictionary<string, string>? named = NamedComments;
        return rule.ActionsIn(branchPosition).Select(action => action.Effect is { Comment: { } comment } effect && named is not null ? effect with { Comment = named[comment] } : action.Effect).ToList();
    }
}
