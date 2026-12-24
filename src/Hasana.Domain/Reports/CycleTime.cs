namespace Hasana.Domain.Reports;

/// <summary>How long a completed task took, or was with the teams asked about, in its two parts, and the Intake wait beside them, all without the days outside the work week.</summary>
public readonly record struct CycleTime(DateTimeOffset CompletedAt, TimeSpan WorkingTime, TimeSpan ReviewWait, TimeSpan IntakeWait)
{
    /// <summary>Whether it is the part of a team that had the task only in its Intake, so that no Cycle time is the team's.</summary>
    public bool IsIntakeOnly { get; init; }

    /// <summary>The whole Cycle time.</summary>
    public TimeSpan Whole => WorkingTime + ReviewWait;
}
