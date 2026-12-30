using Hasana.Application.Filtering;

namespace Hasana.Application.Rules;

/// <summary>The answers of a Rule or of one of its Branches, whose conditions are being chosen.</summary>
public interface IConditionedForm : IConditioned
{
    new FilterGroup? Conditions { get; set; }

    /// <summary>Whether the conditions miss nothing.</summary>
    bool HasCompleteConditions { get; }

    FilterGroup? IConditioned.Conditions => Conditions;
}
