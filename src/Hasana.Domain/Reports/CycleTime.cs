namespace Hasana.Domain.Reports;

/// <summary>How long a completed task took, or was with the teams asked about, in its two parts, and the Intake wait beside them, all without the days outside the work week.</summary>
public readonly record struct CycleTime(DateTimeOffset CompletedAt, TimeSpan WorkingTime, TimeSpan ReviewWait, TimeSpan IntakeWait)
{
    /// <summary>The id of the task.</summary>
    public long TaskId { get; init; }

    /// <summary>The id of the team whose part of the task it is; null for the whole or the part of several.</summary>
    public long? TeamId { get; init; }

    /// <summary>Whether it is the part of a team that had the task only in its Intake.</summary>
    public bool IsIntakeOnly { get; init; }

    /// <summary>The whole Cycle time.</summary>
    public TimeSpan Whole => WorkingTime + ReviewWait;
}
