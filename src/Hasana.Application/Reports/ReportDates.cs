using Hasana.Domain.Calendar;

namespace Hasana.Application.Reports;

/// <summary>The first and the last day a Report counts.</summary>
public sealed record ReportDates(DateOnly From, DateOnly To)
{
    /// <summary>The most days a chart shows week by week: three months.</summary>
    public const int MOST_DAYS_BY_WEEK = 93;

    /// <summary>How many days there are, both ends included.</summary>
    public int Days => To.DayNumber - From.DayNumber + 1;

    /// <summary>The <paramref name="count" /> days up to and including <paramref name="today" />.</summary>
    public static ReportDates LastDays(int count, DateOnly today) => new(today.AddDays(1 - count), today);

    /// <summary>The <paramref name="count" /> months up to and including <paramref name="today" />.</summary>
    public static ReportDates LastMonths(int count, DateOnly today) => new(today.AddMonths(-count).AddDays(1), today);

    /// <summary>The weeks these days fall in, cut to them, or the months when they are more than <see cref="MOST_DAYS_BY_WEEK" />, first to last.</summary>
    public IReadOnlyList<ReportDates> Split(WorkingCalendar calendar)
    {
        List<ReportDates> parts = new();
        for (DateOnly day = From; ; day = parts[^1].To.AddDays(1))
        {
            DateOnly last = Days > MOST_DAYS_BY_WEEK
                ? new DateOnly(day.Year, day.Month, DateTime.DaysInMonth(day.Year, day.Month))
                : WorkingCalendar.EndOfWeek(calendar.StartOfWeek(day));
            if (last >= To)
            {
                parts.Add(new ReportDates(day, To));
                return parts;
            }

            parts.Add(new ReportDates(day, last));
        }
    }

    /// <summary>As many days, up to the day before the first.</summary>
    public ReportDates Before() => new(From.AddDays(-Days), From.AddDays(-1));
}
