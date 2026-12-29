namespace Hasana.Domain.Reviews;

/// <summary>A decision a person wants to record: who, the outcome, the option picked, their words and the version of the request they answer.</summary>
public readonly record struct DecisionAttempt(long DeciderId, DecisionOutcome Outcome, long? OptionId, int Version, string Answer = "")
{
    /// <summary>Whether the decider's agent records it for them.</summary>
    public bool IsByAgent { get; init; }
}
