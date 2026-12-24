namespace Hasana.Domain.Reports;

/// <summary>How long a completed task took, in its two parts, and the Intake wait beside them, all without the days outside the work week.</summary>
public readonly record struct CycleTime(DateTimeOffset CompletedAt, TimeSpan WorkingTime, TimeSpan ReviewWait, TimeSpan IntakeWait)
{
    /// <summary>The whole Cycle time.</summary>
    public TimeSpan Whole => WorkingTime + ReviewWait;
}
