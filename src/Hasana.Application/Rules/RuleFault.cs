using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>Something a Rule names and cannot use.</summary>
public sealed record RuleFault(RulePart Part, RuleFaultReason Reason)
{
    /// <summary>What the thing is or was called; null when the reader may not know it or nobody does.</summary>
    public string? Name { get; init; }

    /// <summary>That <paramref name="part" /> cannot be used for <paramref name="reason" />.</summary>
    public static RuleFault Of(RulePart part, RuleFaultReason reason) => new(part, reason);

    /// <summary>The fault about a thing called <paramref name="name" />.</summary>
    public RuleFault Called(string? name) => this with { Name = name };

    /// <summary>How far a Rule with <paramref name="faults" /> works.</summary>
    public static RuleHealth HealthOf(IReadOnlyCollection<RuleFault> faults)
    {
        if (faults.Count == 0)
            return RuleHealth.Works;

        return faults.Any(fault => fault.Part.Step != RuleStepKind.Action) ? RuleHealth.Stops : RuleHealth.SkipsActions;
    }
}
