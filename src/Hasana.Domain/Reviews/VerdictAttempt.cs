namespace Hasana.Domain.Reviews;

/// <summary>A verdict a person wants to give: who, which, the number of the round they answer and the revision of it they saw.</summary>
public readonly record struct VerdictAttempt(long ReviewerId, Verdict Verdict, int Round, int Revision)
{
    /// <summary>Whether the reviewer's agent gives it for them.</summary>
    public bool IsByAgent { get; init; }

    /// <summary>Whether it is to take the place of the one the reviewer gave before on the round.</summary>
    public bool IsChange { get; init; }
}
