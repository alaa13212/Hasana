using System.Globalization;
using Hasana.Application.Setup;
using Hasana.Domain.Calendar;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Domain.Tests.Calendar;

public sealed class WorkingCalendarTests
{
    private static readonly DateOnly WEDNESDAY = new(2026, 12, 9);
    private static readonly DateOnly SUNDAY = new(2026, 12, 13);

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public void N_working_days_skip_the_days_outside_the_work_week()
    {
        WorkingCalendar calendar = Riyadh();

        Assert.Equal(SUNDAY, calendar.AddWorkingDays(WEDNESDAY, 2));
    }

    [Fact]
    public void N_working_days_count_from_the_creation_day_in_the_organisation_time_zone()
    {
        WorkingCalendar calendar = Riyadh();
        DateTimeOffset createdAfterRiyadhMidnight = new(2026, 12, 9, 21, 30, 0, TimeSpan.Zero);

        Assert.Equal(SUNDAY, calendar.AddWorkingDays(calendar.DayOf(createdAfterRiyadhMidnight), 1));
    }

    [Fact]
    public void A_day_starts_at_midnight_in_the_organisation_time_zone()
    {
        WorkingCalendar calendar = Riyadh();

        Assert.Equal(new DateTimeOffset(2026, 12, 8, 21, 0, 0, TimeSpan.Zero), calendar.StartOf(WEDNESDAY));
    }

    [Fact]
    public void Today_turns_over_at_midnight_in_the_organisation_time_zone()
    {
        WorkingCalendar calendar = Riyadh();
        _clock.SetUtcNow(new DateTimeOffset(2026, 12, 8, 20, 59, 59, TimeSpan.Zero));
        DateOnly beforeMidnight = calendar.Today;

        _clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(new DateOnly(2026, 12, 8), beforeMidnight);
        Assert.Equal(WEDNESDAY, calendar.Today);
    }

    [Fact]
    public void A_task_is_late_once_its_due_date_has_ended_in_the_organisation_time_zone()
    {
        WorkingCalendar calendar = Riyadh();
        DateOnly due = new(2026, 12, 8);
        _clock.SetUtcNow(new DateTimeOffset(2026, 12, 8, 20, 59, 59, TimeSpan.Zero));
        bool isLateOnItsLastSecond = calendar.IsLate(due);

        _clock.Advance(TimeSpan.FromSeconds(1));

        Assert.False(isLateOnItsLastSecond);
        Assert.True(calendar.IsLate(due));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(7)]
    public void What_has_waited_longer_than_N_working_days_entered_before_the_returned_moment(int days)
    {
        WorkingCalendar calendar = Riyadh();

        DateTimeOffset moment = calendar.WaitedLongerThan(days);

        Assert.True(calendar.WorkingDaysBetween(calendar.DayOf(moment.AddSeconds(-1)), calendar.Today) > days);
        Assert.False(calendar.WorkingDaysBetween(calendar.DayOf(moment), calendar.Today) > days);
    }

    [Theory]
    [InlineData("2026-12-09", "2026-12-13", 2)]
    [InlineData("2026-12-10", "2026-12-12", 0)]
    [InlineData("2026-12-11", "2026-12-19", 5)]
    [InlineData("2026-12-13", "2026-12-13", 0)]
    public void Working_days_between_two_dates_count_the_working_days_after_the_first_up_to_the_second(string start, string end, int expected)
    {
        WorkingCalendar calendar = Riyadh();

        Assert.Equal(expected, calendar.WorkingDaysBetween(Day(start), Day(end)));
    }

    [Fact]
    public void An_end_before_the_start_has_no_working_days_between()
    {
        WorkingCalendar calendar = Riyadh();

        Assert.Equal(0, calendar.WorkingDaysBetween(SUNDAY, WEDNESDAY));
    }

    [Fact]
    public void N_working_days_follow_whichever_days_make_up_the_work_week()
    {
        WorkingCalendar calendar = new(
            new CalendarSettings([DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday], "Europe/London"),
            _clock);

        Assert.Equal(new DateOnly(2026, 12, 14), calendar.AddWorkingDays(new DateOnly(2026, 12, 10), 2));
    }

    [Theory]
    [InlineData("2026-12-11", false)]
    [InlineData("2026-12-12", false)]
    [InlineData("2026-12-13", true)]
    [InlineData("2027-03-10", true)]
    public void Every_day_of_the_work_week_is_a_working_day_holidays_included(string day, bool isWorkingDay)
    {
        WorkingCalendar calendar = Riyadh();

        Assert.Equal(isWorkingDay, calendar.IsWorkingDay(Day(day)));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(3, 2)]
    [InlineData(7, 5)]
    [InlineData(14, 10)]
    public void A_count_of_all_days_holds_its_share_of_the_work_week_and_at_least_one_working_day_unless_it_is_none(int days, int workingDays) =>
        Assert.Equal(workingDays, Riyadh().WorkingDaysAmong(days));

    [Fact]
    public void A_work_week_with_no_days_is_refused()
    {
        Assert.Throws<ArgumentException>(() => new WorkingCalendar(new CalendarSettings([], "Asia/Riyadh"), _clock));
    }

    [Fact]
    public void Adding_a_negative_number_of_working_days_is_refused()
    {
        WorkingCalendar calendar = Riyadh();

        Assert.Throws<ArgumentOutOfRangeException>(() => calendar.AddWorkingDays(WEDNESDAY, -1));
    }

    [Fact]
    public void Zero_working_days_end_on_the_start_day_even_when_it_is_not_a_working_day()
    {
        WorkingCalendar calendar = Riyadh();
        DateOnly friday = new(2026, 12, 11);

        Assert.Equal(friday, calendar.AddWorkingDays(friday, 0));
    }

    [Theory]
    [InlineData("2026-12-08", "2026-12-10")]
    [InlineData("2026-12-10", "2026-12-10")]
    [InlineData("2026-12-11", "2026-12-10")]
    [InlineData("2026-12-12", "2026-12-10")]
    public void Last_working_day_of_week_returns_the_last_working_day_of_the_current_work_week(string now, string expected)
    {
        WorkingCalendar calendar = Riyadh();
        _clock.SetUtcNow(new DateTimeOffset(Day(now).ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero));

        Assert.Equal(Day(expected), calendar.LastWorkingDayOfWeek());
    }

    [Theory]
    [InlineData("2026-12-09", "2026-12-11")]
    [InlineData("2026-12-12", "2026-12-11")]
    [InlineData("2026-12-13", "2026-12-11")]
    public void Last_working_day_of_week_follows_monday_to_friday_work_weeks(string now, string expected)
    {
        WorkingCalendar calendar = new(
            new CalendarSettings([DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday], "Europe/London"),
            _clock);
        _clock.SetUtcNow(new DateTimeOffset(Day(now).ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero));

        Assert.Equal(Day(expected), calendar.LastWorkingDayOfWeek());
    }

    [Fact]
    public void Last_working_day_of_week_handles_non_contiguous_work_weeks()
    {
        WorkingCalendar calendar = new(
            new CalendarSettings([DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday], "Europe/London"),
            _clock);
        _clock.SetUtcNow(new DateTimeOffset(Day("2026-12-14").ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero));

        Assert.Equal(Day("2026-12-18"), calendar.LastWorkingDayOfWeek());
    }

    [Theory]
    [InlineData("2026-12-12", "2026-12-12")]
    [InlineData("2026-12-16", "2026-12-12")]
    [InlineData("2026-12-18", "2026-12-12")]
    public void A_week_starts_on_the_working_day_after_the_days_off(string day, string expected)
    {
        WorkingCalendar calendar = new(
            new CalendarSettings([DayOfWeek.Saturday, DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday], "Asia/Riyadh"),
            _clock);

        Assert.Equal(Day(expected), calendar.StartOfWeek(Day(day)));
    }

    [Theory]
    [InlineData("2026-12-08T09:00Z", "2026-12-08T13:00Z", 4)]
    [InlineData("2026-12-10T19:00Z", "2026-12-12T22:00Z", 3)]
    [InlineData("2026-12-11T10:00Z", "2026-12-12T10:00Z", 0)]
    [InlineData("2026-12-08T13:00Z", "2026-12-08T09:00Z", 0)]
    public void Time_on_working_days_is_exact_and_leaves_out_the_days_outside_the_work_week(string start, string end, int hours) =>
        Assert.Equal(TimeSpan.FromHours(hours), Riyadh().TimeOnWorkingDays(Moment(start), Moment(end)));

    [Theory]
    [InlineData("2026-12-09", 0)]
    [InlineData("2026-12-10", 0)]
    [InlineData("2026-12-11", 1)]
    [InlineData("2026-12-13", 1)]
    [InlineData("2026-12-14", 2)]
    public void Something_past_its_date_is_late_by_its_working_days_and_one_at_least(string day, int days) =>
        Assert.Equal(days, Riyadh().DaysLate(Day("2026-12-10"), Day(day)));

    private WorkingCalendar Riyadh() => new(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"), _clock);

    private static DateTimeOffset Moment(string isoMoment) => DateTimeOffset.Parse(isoMoment, CultureInfo.InvariantCulture);

    private static DateOnly Day(string isoDate) => DateOnly.Parse(isoDate, CultureInfo.InvariantCulture);
}
