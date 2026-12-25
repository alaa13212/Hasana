using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>A Rule that uses something about to be removed, with the name of its project.</summary>
/// <param name="HasToStop">Whether the Rule stops altogether once the thing is gone; false when it goes on and skips an action.</param>
public sealed record RuleInUse(long Id, string Name, string ProjectName, bool HasToStop)
{
    /// <summary>Tells of <paramref name="rule" />, which needs its project loaded.</summary>
    public static RuleInUse From(Rule rule, bool hasToStop) => new(rule.Id, rule.Name, rule.Project.Name, hasToStop);
}
