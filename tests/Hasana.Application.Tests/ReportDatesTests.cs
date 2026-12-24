using Hasana.Application.Reports;
using Hasana.Domain.Calendar;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Application.Tests;

public sealed class ReportDatesTests
{
    private static readonly WorkingCalendar CALENDAR = new(
        new CalendarSettings([DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday], "Asia/Riyadh"),
        new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void Weeks_begin_with_the_work_week_and_are_cut_to_the_period()
    {
        ReportDates dates = new(new DateOnly(2026, 11, 25), new DateOnly(2026, 12, 8));

        Assert.Equal([Dates("2026-11-25", "2026-11-28"), Dates("2026-11-29", "2026-12-05"), Dates("2026-12-06", "2026-12-08")], dates.Split(CALENDAR));
    }

    [Fact]
    public void Three_months_go_by_week_and_a_day_more_than_93_by_month()
    {
        DateOnly to = new(2026, 12, 8);

        Assert.Equal(14, new ReportDates(to.AddDays(-92), to).Split(CALENDAR).Count);
        Assert.Equal([Dates("2026-09-06", "2026-09-30"), Dates("2026-10-01", "2026-10-31"), Dates("2026-11-01", "2026-11-30"), Dates("2026-12-01", "2026-12-08")],
            new ReportDates(to.AddDays(-93), to).Split(CALENDAR));
    }

    [Fact]
    public void One_day_is_one_point() => Assert.Equal([Dates("2026-12-08", "2026-12-08")], Dates("2026-12-08", "2026-12-08").Split(CALENDAR));

    private static ReportDates Dates(string from, string to) =>
        new(DateOnly.ParseExact(from, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), DateOnly.ParseExact(to, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
}
