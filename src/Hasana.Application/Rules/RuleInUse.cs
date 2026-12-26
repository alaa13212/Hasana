using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>A Rule that uses something about to be removed.</summary>
/// <param name="HolderName">The name of the Rule's project, or of the team or person whose Intake or My Tasks it belongs to.</param>
/// <param name="HasToStop">Whether the Rule stops altogether once the thing is gone; false when it goes on and skips an action.</param>
public sealed record RuleInUse(long Id, string Name, string HolderName, bool HasToStop)
{
    /// <summary>Whether the Rule belongs to an Intake.</summary>
    public bool IsOfIntake { get; init; }

    /// <summary>Whether the Rule belongs to the reader's own My Tasks.</summary>
    public bool IsMine { get; init; }

    /// <summary>Tells of <paramref name="rule" />, read with its project, team or person.</summary>
    public static RuleInUse From(Rule rule, bool hasToStop) => new(rule.Id, rule.Name, rule.HolderName, hasToStop) { IsOfIntake = rule.Holder.IsIntake, IsMine = rule.Holder.IsPerson };
}
