namespace Hasana.Application.Rules;

/// <summary>What is read beside a run of a Rule.</summary>
/// <param name="Task">The task it ran on, as the reader may know it.</param>
/// <param name="IsCauseKnown">Whether the reader may read the project of the Rule that set it off.</param>
public readonly record struct RuleRunReadout(RuleRunTask Task, bool IsCauseKnown)
{
    /// <summary>The Branches the task took; null for a Rule without Branches.</summary>
    public RuleRouteView? Route { get; init; }
}
