using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>A Rule that uses something about to be removed.</summary>
/// <param name="HolderName">The name of the Rule's project, or of the team whose Intake it belongs to.</param>
/// <param name="HasToStop">Whether the Rule stops altogether once the thing is gone; false when it goes on and skips an action.</param>
public sealed record RuleInUse(long Id, string Name, string HolderName, bool HasToStop)
{
    /// <summary>Whether the Rule belongs to an Intake.</summary>
    public bool IsOfIntake { get; init; }

    /// <summary>Tells of <paramref name="rule" />, read with its project or team.</summary>
    public static RuleInUse From(Rule rule, bool hasToStop) => new(rule.Id, rule.Name, rule.HolderName, hasToStop) { IsOfIntake = rule.Holder.IsIntake };
}
