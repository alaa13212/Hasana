namespace Hasana.Domain.Reviews;

/// <summary>Where the verdicts of a round leave the work.</summary>
public enum ReviewOutcome
{
    Pending,

    Approved,

    ChangesRequested,

    Rejected,
}
