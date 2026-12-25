using Hasana.Application.Filtering;
using Hasana.Domain.ProjectTemplates;

namespace Hasana.Application.Rules;

/// <summary>What is read beside a Rule.</summary>
/// <param name="Conditions">The Rule's conditions, those that name something gone marked; null for none.</param>
/// <param name="Recent">What the Rule did lately; null for nothing.</param>
public readonly record struct RuleReadout(FilterGroup? Conditions, RecentRuns? Recent)
{
    /// <summary>What to show for each stored comment of the Rule's actions, with what it mentions named; null to show them as stored.</summary>
    public IReadOnlyDictionary<string, string>? NamedComments { get; init; }

    /// <summary>The part of a project template the Rule is read from, with who saved it last; null for a Rule of a project.</summary>
    public ProjectTemplatePart? Part { get; init; }

    /// <summary>What the Rule names and cannot use; null where that is not asked for.</summary>
    public IReadOnlyList<RuleFault>? Faults { get; init; }
}
