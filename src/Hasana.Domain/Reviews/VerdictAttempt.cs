namespace Hasana.Domain.Reviews;

/// <summary>A verdict a person wants to give: who, which, the number of the round they answer and the revision of it they saw.</summary>
public readonly record struct VerdictAttempt(long ReviewerId, Verdict Verdict, int Round, int Revision = 0);
