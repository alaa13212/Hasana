using Hasana.Application.Filtering;

namespace Hasana.Application.Rules;

/// <summary>What is still to be finished in the conditions of a Rule.</summary>
/// <param name="Conditions">The conditions that miss what they compare with.</param>
/// <param name="EmptyGroups">The groups that hold no condition and no group.</param>
public sealed record UnfinishedConditions(IReadOnlyList<FilterCondition> Conditions, IReadOnlyList<FilterGroup> EmptyGroups)
{
    /// <summary>Nothing unfinished.</summary>
    public static readonly UnfinishedConditions NONE = new([], []);

    /// <summary>Whether nothing is unfinished.</summary>
    public bool IsNone => Conditions.Count == 0 && EmptyGroups.Count == 0;
}
