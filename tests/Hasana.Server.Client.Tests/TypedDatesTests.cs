using Hasana.Application.Setup;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Calendar;
using Hasana.Server.Client.Components;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class TypedDatesTests
{
    /// <summary>Late on Tuesday 22 December 2026 in UTC, when it is Wednesday in Riyadh.</summary>
    private static readonly DateTimeOffset LATE_ON_TUESDAY = new(2026, 12, 22, 22, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("28 dec", "2026-12-28")]
    [InlineData("28 December", "2026-12-28")]
    [InlineData("dec 28", "2026-12-28")]
    [InlineData("Dec 28, 2027", "2027-12-28")]
    [InlineData("28", "2026-12-28")]
    [InlineData("23", "2026-12-23")]
    [InlineData("5", "2027-01-05")]
    [InlineData("28/12", "2026-12-28")]
    [InlineData("28/12/2026", "2026-12-28")]
    [InlineData("28/12/26", "2026-12-28")]
    [InlineData("2026-12-28", "2026-12-28")]
    [InlineData("28-12-2026", "2026-12-28")]
    [InlineData("today", "2026-12-23")]
    [InlineData(" Tomorrow ", "2026-12-24")]
    [InlineData("next week", "2026-12-27")]
    [InlineData("+3", "2026-12-26")]
    [InlineData("fri", "2026-12-25")]
    [InlineData("Sunday", "2026-12-27")]
    [InlineData("wed", "2026-12-30")]
    [InlineData("28 ديسمبر", "2026-12-28")]
    [InlineData("٢٨ ديسمبر", "2026-12-28")]
    [InlineData("٢٨/١٢/٢٠٢٦", "2026-12-28")]
    [InlineData("+٣", "2026-12-26")]
    [InlineData("۲۸ dec", "2026-12-28")]
    [InlineData("اليوم", "2026-12-23")]
    [InlineData("غدا", "2026-12-24")]
    [InlineData("غدًا", "2026-12-24")]
    [InlineData("الأسبوع القادم", "2026-12-27")]
    [InlineData("الاسبوع التالي", "2026-12-27")]
    [InlineData("الأحد", "2026-12-27")]
    [InlineData("يوم الاحد", "2026-12-27")]
    [InlineData("الإثنين", "2026-12-28")]
    [InlineData("٢٠ أغسطس ٢٠٢٧", "2027-08-20")]
    public void A_day_is_understood_in_either_language_and_counts_from_today_in_the_organisation_s_time_zone(string text, string day) =>
        Assert.Equal((null, day), Read(text));

    [Theory]
    [InlineData("this friday", "2027-01-01")]
    [InlineData("This Tue", "2027-01-05")]
    [InlineData("next friday", "2027-01-08")]
    [InlineData("Next Sun", "2027-01-03")]
    [InlineData("next tuesday", "2027-01-05")]
    [InlineData("الجمعة القادمة", "2027-01-08")]
    [InlineData("يوم الجمعة القادم", "2027-01-08")]
    [InlineData("الجمعة المقبلة", "2027-01-08")]
    [InlineData("يوم الأحد المقبل", "2027-01-03")]
    [InlineData("الجمعة التالية", "2027-01-08")]
    [InlineData("الأربعاء التالي", "2027-01-06")]
    public void This_weekday_is_the_first_after_today_and_the_next_one_is_in_the_week_after_the_current_one(string text, string day) =>
        Assert.Equal((null, day), Read(text, new DateTimeOffset(2026, 12, 29, 9, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void The_week_after_the_current_one_starts_on_the_organisation_s_own_first_day()
    {
        DateTimeOffset sunday = new(2026, 12, 27, 9, 0, 0, TimeSpan.Zero);
        DayOfWeek[] fromMonday = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

        Assert.Equal(new DateRange(null, new DateOnly(2027, 1, 8)), Reader(sunday).Read("next friday"));
        Assert.Equal(new DateRange(null, new DateOnly(2027, 1, 1)), Reader(sunday, fromMonday).Read("next friday"));
    }

    [Theory]
    [InlineData("3/1", "2027-01-03")]
    [InlineData("3/1/2026", "2026-01-03")]
    [InlineData("3/8", "2026-08-03")]
    [InlineData("23 jun", "2026-06-23")]
    [InlineData("22 jun", "2027-06-22")]
    [InlineData("29 feb", "2028-02-29")]
    public void The_day_comes_first_and_a_day_without_a_year_is_of_this_one_unless_that_is_over_six_months_ago(string text, string day) =>
        Assert.Equal((null, day), Read(text));

    [Theory]
    [InlineData("20 - 28 dec", "2026-12-20", "2026-12-28")]
    [InlineData("20-28 dec", "2026-12-20", "2026-12-28")]
    [InlineData("28 – 5 jan", "2026-12-28", "2027-01-05")]
    [InlineData("20 dec - 5 jan", "2026-12-20", "2027-01-05")]
    [InlineData("20 dec - 5 jan 2028", "2027-12-20", "2028-01-05")]
    [InlineData("2026-12-20 - 2026-12-28", "2026-12-20", "2026-12-28")]
    [InlineData("today to +3", "2026-12-23", "2026-12-26")]
    [InlineData("mon - fri", "2026-12-21", "2026-12-25")]
    [InlineData("٢٠ إلى ٢٨ ديسمبر", "2026-12-20", "2026-12-28")]
    [InlineData("20 حتى 28 ديسمبر", "2026-12-20", "2026-12-28")]
    public void A_range_sets_both_days(string text, string start, string end) => Assert.Equal((start, end), Read(text));

    [Theory]
    [InlineData("2027-01-10", "1 nov", null, "2027-11-01")]
    [InlineData("2027-01-10", "28 dec", null, "2027-12-28")]
    [InlineData("2027-01-10", "3 jan", null, "2027-01-03")]
    [InlineData("2027-04-10", "1 nov", null, "2027-11-01")]
    [InlineData("2027-04-10", "1 jan", null, "2027-01-01")]
    [InlineData("2027-04-10", "29 feb", null, "2028-02-29")]
    [InlineData("2027-01-10", "28 dec - 5 jan", "2026-12-28", "2027-01-05")]
    [InlineData("2027-01-10", "28 - 5 jan", "2026-12-28", "2027-01-05")]
    [InlineData("2027-04-10", "20 - 28 dec", "2027-12-20", "2027-12-28")]
    public void Early_in_a_year_a_day_without_a_year_is_never_of_the_last_one_but_as_the_start_of_a_range_over_the_new_year(string today, string text, string? start, string day) =>
        Assert.Equal((start, day), Read(text, new DateTimeOffset(today.ParseIsoDate(), new TimeOnly(9, 0), TimeSpan.Zero)));

    [Theory]
    [InlineData("")]
    [InlineData("soon")]
    [InlineData("32")]
    [InlineData("0")]
    [InlineData("31 feb")]
    [InlineData("12/28")]
    [InlineData("28/12/0001")]
    [InlineData("28/12/9999")]
    [InlineData("1/2/3/4")]
    [InlineData("+")]
    [InlineData("+99999")]
    [InlineData("99999999999")]
    [InlineData("28 dec - 20 dec 2026")]
    [InlineData("- 28 dec")]
    [InlineData("28 dec -")]
    [InlineData("-")]
    [InlineData("/")]
    public void Anything_else_is_not_understood(string text) => Assert.Null(Reader().Read(text));

    [Theory]
    [InlineData("20", "2026-12-28", "2026-12-20")]
    [InlineData("20", "2027-02-28", "2027-02-20")]
    [InlineData("mon", "2027-01-28", "2026-12-28")]
    [InlineData("fri", "2026-12-24", "2026-12-18")]
    [InlineData("this fri", "2026-12-24", "2026-12-25")]
    [InlineData("29 dec", "2026-12-28", "2026-12-29")]
    [InlineData("tomorrow", "2026-12-23", "2026-12-24")]
    [InlineData("20", null, "2027-01-20")]
    public void A_start_typed_alone_is_read_near_the_day_the_range_ends_on(string text, string? end, string start) =>
        Assert.Equal(start, Reader().ReadStart(text, end?.ParseIsoDate()).ToIsoDate());

    private static (string?, string?)? Read(string text, DateTimeOffset? now = null) => Reader(now).Read(text) is { } range ? (range.Start.ToIsoDate(), range.End.ToIsoDate()) : null;

    private static TypedDates Reader(DateTimeOffset? now = null, IReadOnlyList<DayOfWeek>? workWeek = null) =>
        new(new WorkingCalendar(new CalendarSettings(workWeek ?? SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"), new FakeTimeProvider(now ?? LATE_ON_TUESDAY)));
}
