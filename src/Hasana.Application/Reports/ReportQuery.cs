using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Reports;

/// <summary>What days a Report is opened on and how its table is grouped.</summary>
public sealed class ReportQuery
{
    /// <summary>The most days one Report covers.</summary>
    public const int MAX_DAYS = 3660;

    private const int FOUR_WEEKS_DAYS = 28;
    private const int QUARTER_MONTHS = 3;
    private const int HALF_YEAR_MONTHS = 6;
    private const int YEAR_MONTHS = 12;

    [DefinedValue(Refusal.InvalidReportPeriod)]
    public ReportPeriod Period { get; set; }

    /// <summary>The first day of the reader's own dates; unread for any other period.</summary>
    public DateOnly? From { get; set; }

    /// <summary>The last day of the reader's own dates; unread for any other period.</summary>
    public DateOnly? To { get; set; }

    /// <summary>How the table is grouped; null, or a grouping that does not fit the Report, for the one it starts with.</summary>
    public ReportGroupBy? By { get; set; }

    /// <summary>The days asked for as of <paramref name="today" />; refuses the reader's own dates with <see cref="Refusal.InvalidReportPeriod" />.</summary>
    public ReportDates DatesOn(DateOnly today) => Period switch
    {
        ReportPeriod.FourWeeks => ReportDates.LastDays(FOUR_WEEKS_DAYS, today),
        ReportPeriod.ThreeMonths => ReportDates.LastMonths(QUARTER_MONTHS, today),
        ReportPeriod.SixMonths => ReportDates.LastMonths(HALF_YEAR_MONTHS, today),
        ReportPeriod.TwelveMonths => ReportDates.LastMonths(YEAR_MONTHS, today),
        _ => OwnDates(),
    };

    /// <summary>The dates the reader picked, refused when one is missing, they are out of order or too many, or the calendar has no period before them.</summary>
    private ReportDates OwnDates()
    {
        if (From is not { } from || To is not { } to || from > to || to == DateOnly.MaxValue)
            throw new RefusedException(Refusal.InvalidReportPeriod);

        ReportDates dates = new(from, to);
        if (dates.Days > MAX_DAYS || from.DayNumber <= dates.Days)
            throw new RefusedException(Refusal.InvalidReportPeriod);

        return dates;
    }
}
