namespace Hasana.Application.Reports;

/// <summary>What a number of a Report counted a task for.</summary>
/// <param name="Time">The Cycle time, Review wait or Intake wait counted, or the longest of <paramref name="Reviews" />.</param>
/// <param name="Reviews">The reviews and decisions of the task counted, the longest first; none for a number of tasks.</param>
public sealed record ReportedTask(TimeSpan Time, IReadOnlyList<ReportedReview> Reviews)
{
    /// <summary>A task counted for <paramref name="time" /> of its own.</summary>
    public static ReportedTask From(TimeSpan time) => new(time, []);

    /// <summary>A task counted for <paramref name="reviews" />, at least one.</summary>
    public static ReportedTask From(IEnumerable<ReportedReview> reviews)
    {
        List<ReportedReview> longestFirst = reviews.OrderByDescending(review => review.Time).ToList();
        return new ReportedTask(longestFirst[0].Time, longestFirst);
    }
}
