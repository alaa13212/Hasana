namespace Hasana.Application.Reports;

/// <summary>The stretch of days a Report covers, up to today unless it has its own dates.</summary>
public enum ReportPeriod
{
    /// <summary>The last three months, which a Report starts on.</summary>
    ThreeMonths,

    /// <summary>The last 28 days.</summary>
    FourWeeks,

    SixMonths,

    TwelveMonths,

    /// <summary>The dates the reader picked.</summary>
    OwnDates,
}
