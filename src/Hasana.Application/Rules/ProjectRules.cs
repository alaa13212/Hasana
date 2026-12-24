using Hasana.Application.Search;

namespace Hasana.Application.Rules;

/// <summary>The Rules of a project in the order they run, what they name, and whether the reader makes and changes them.</summary>
/// <param name="IsPaused">Whether the Rules wait, the project being completed.</param>
public sealed record ProjectRules(long ProjectId, string ProjectName, bool CanChange, bool IsPaused, RuleChoices Choices, IReadOnlyList<RuleView> Rules)
{
    /// <summary>What the conditions of the Rules name, as far as the reader may see it.</summary>
    public SearchNames ConditionNames { get; init; } = new([]);
}
