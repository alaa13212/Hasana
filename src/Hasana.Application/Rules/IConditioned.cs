using Hasana.Application.Filtering;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>A Rule or one of its Branches, which only some tasks get into.</summary>
public interface IConditioned
{
    /// <summary>The filter a task must pass; null for none.</summary>
    FilterGroup? Conditions { get; }

    /// <summary>The <see cref="RuleBranch.Id" /> of the Branch; null for the Rule itself.</summary>
    Guid? BranchId => null;
}
