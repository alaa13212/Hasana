namespace Hasana.Application.Reports;

/// <summary>What a number of a Report counted and the list behind it leaves out.</summary>
/// <param name="PrivateTasks">How many tasks the reader may not read.</param>
/// <param name="OtherReviews">How many reviews and decisions of people whose figures the reader may not see.</param>
public sealed record ReportRemainder(int PrivateTasks, int OtherReviews);
