namespace Hasana.Application.Reports;

/// <summary>What a number of a Report counted and the list behind it leaves out.</summary>
/// <param name="PrivateTasks">How many tasks the reader may not read.</param>
/// <param name="OtherReviews">How many reviews and decisions of people whose figures the reader may not see.</param>
public sealed record ReportRemainder(int PrivateTasks, int OtherReviews)
{
    /// <summary>What <paramref name="readout" /> leaves out.</summary>
    public static ReportRemainder From(ReportRemainderReadout readout) => new(readout.CountedTasks - readout.ReadableTasks, readout.OtherReviews);
}

/// <summary>How many tasks a number of a Report counted, how many of them the reader may read, and how many reviews of other reviewers it counted.</summary>
public readonly record struct ReportRemainderReadout(int CountedTasks, int ReadableTasks, int OtherReviews);
