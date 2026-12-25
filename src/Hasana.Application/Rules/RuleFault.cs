using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>Something a Rule names and cannot use.</summary>
/// <param name="Name">What the thing is or was called; null when the reader may not know it or nobody does.</param>
public sealed record RuleFault(RulePart Part, RuleFaultReason Reason, string? Name)
{
    /// <summary>That <paramref name="part" />, which is or was called what <paramref name="gone" /> says, cannot be used.</summary>
    public static RuleFault Of(RulePart part, (RuleFaultReason Reason, string? Name) gone) => new(part, gone.Reason, gone.Name);

    /// <summary>How far a Rule with <paramref name="faults" /> works.</summary>
    public static RuleHealth HealthOf(IReadOnlyCollection<RuleFault> faults)
    {
        if (faults.Count == 0)
            return RuleHealth.Works;

        return faults.Any(fault => fault.Part.Step != RuleStepKind.Action) ? RuleHealth.Stops : RuleHealth.SkipsActions;
    }
}
