namespace Hasana.Application.Reports;

/// <summary>The first and the last day a Report counts.</summary>
public sealed record ReportDates(DateOnly From, DateOnly To)
{
    /// <summary>How many days there are, both ends included.</summary>
    public int Days => To.DayNumber - From.DayNumber + 1;

    /// <summary>As many days, up to the day before the first.</summary>
    public ReportDates Before() => new(From.AddDays(-Days), From.AddDays(-1));
}
