namespace Hasana.Domain.Reviews;

/// <summary>A verdict a person wants to give: who, which, and the number of the round they answer.</summary>
public readonly record struct VerdictAttempt(long ReviewerId, Verdict Verdict, int Round);
