using Hasana.Application.Filtering;

namespace Hasana.Application.Rules;

/// <summary>A Rule or one of its Branches, which only some tasks get into.</summary>
public interface IConditioned
{
    /// <summary>The filter a task must pass; null for none.</summary>
    FilterGroup? Conditions { get; }
}
