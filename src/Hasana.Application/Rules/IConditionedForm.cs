using Hasana.Application.Filtering;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>The answers of a Rule or of one of its Branches, whose conditions are being chosen.</summary>
public interface IConditionedForm : IConditioned
{
    new FilterGroup? Conditions { get; set; }

    /// <summary>Whether the conditions miss nothing.</summary>
    bool HasCompleteConditions { get; }

    /// <summary>The <see cref="RuleBranch.Id" /> of the Branch this one was copied from since the last save; null for the Rule and for any other Branch.</summary>
    Guid? CopyOf => null;

    FilterGroup? IConditioned.Conditions => Conditions;
}
