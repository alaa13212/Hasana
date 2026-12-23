namespace Hasana.Application.Reports;

/// <summary>The first and the last day a Report counts.</summary>
public sealed record ReportDates(DateOnly From, DateOnly To)
{
    /// <summary>How many days there are, both ends included.</summary>
    public int Days => To.DayNumber - From.DayNumber + 1;

    /// <summary>The <paramref name="count" /> days up to and including <paramref name="today" />.</summary>
    public static ReportDates LastDays(int count, DateOnly today) => new(today.AddDays(1 - count), today);

    /// <summary>The <paramref name="count" /> months up to and including <paramref name="today" />.</summary>
    public static ReportDates LastMonths(int count, DateOnly today) => new(today.AddMonths(-count).AddDays(1), today);

    /// <summary>As many days, up to the day before the first.</summary>
    public ReportDates Before() => new(From.AddDays(-Days), From.AddDays(-1));
}
