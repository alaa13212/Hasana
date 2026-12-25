namespace Hasana.Application.Reports;

/// <summary>What a number of a Report counted a task for.</summary>
/// <param name="Time">The Cycle time, Review wait or Intake wait counted, or the longest of <paramref name="Reviews" />.</param>
/// <param name="Reviews">The reviews and decisions of the task counted, the longest first; none for a number of tasks.</param>
public sealed record ReportedTask(TimeSpan Time, IReadOnlyList<ReportedReview> Reviews);
