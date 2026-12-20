using Hasana.Application.Setup;
using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Domain.Tests;

public sealed class StatusScheduleTests
{
    private static readonly DateTimeOffset SET_AT = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly SET_ON = new(2026, 12, 8);

    private readonly FakeTimeProvider _clock = new(SET_AT);

    [Fact]
    public void A_weekly_update_is_due_on_the_last_Working_day_of_the_next_week_and_late_the_day_after()
    {
        StatusSchedule schedule = Schedule(StatusCadence.Weekly);

        Assert.Null(At(schedule, new DateOnly(2026, 12, 10)).OwingAfter(null));
        Assert.Null(At(schedule, new DateOnly(2026, 12, 16)).OwingAfter(null));
        Assert.Equal(new StatusOwing(new DateOnly(2026, 12, 17), IsLate: false, SET_ON), At(schedule, new DateOnly(2026, 12, 17)).OwingAfter(null));
        Assert.Equal(new StatusOwing(new DateOnly(2026, 12, 17), IsLate: true, SET_ON), At(schedule, new DateOnly(2026, 12, 18)).OwingAfter(null));
        Assert.Equal(new StatusOwing(new DateOnly(2026, 12, 24), IsLate: true, SET_ON), At(schedule, new DateOnly(2026, 12, 26)).OwingAfter(null));
    }

    [Fact]
    public void Every_two_weeks_counts_fortnights_from_the_week_the_cadence_was_set()
    {
        StatusSchedule schedule = Schedule(StatusCadence.EveryTwoWeeks);

        Assert.Null(At(schedule, new DateOnly(2026, 12, 17)).OwingAfter(null));
        Assert.Null(At(schedule, new DateOnly(2026, 12, 24)).OwingAfter(null));
        Assert.Equal(new StatusOwing(new DateOnly(2026, 12, 31), IsLate: false, SET_ON), At(schedule, new DateOnly(2026, 12, 31)).OwingAfter(null));
        Assert.Equal(new StatusPeriod(new DateOnly(2027, 1, 3), new DateOnly(2027, 1, 16)), schedule.PeriodOf(new DateOnly(2027, 1, 10)));
    }

    [Fact]
    public void A_monthly_update_is_due_on_the_last_Working_day_of_the_month()
    {
        StatusSchedule schedule = Schedule(StatusCadence.Monthly);

        Assert.Null(At(schedule, new DateOnly(2026, 12, 31)).OwingAfter(null));
        Assert.Equal(new DateOnly(2027, 4, 29), schedule.DueDateOf(schedule.PeriodOf(new DateOnly(2027, 4, 3))));
        Assert.Equal(new StatusOwing(new DateOnly(2027, 1, 31), IsLate: true, SET_ON), At(schedule, new DateOnly(2027, 2, 1)).OwingAfter(null));
    }

    [Fact]
    public void Any_update_in_the_period_counts_and_a_stopping_status_stops_the_cadence_until_a_later_update()
    {
        StatusSchedule schedule = Schedule(StatusCadence.Weekly);
        DateTimeOffset monday = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);

        Assert.Null(At(schedule, new DateOnly(2026, 12, 18)).OwingAfter(new StatusMark(monday, StatusUpdateValue.AtRisk)));
        Assert.Equal(new StatusOwing(new DateOnly(2026, 12, 24), IsLate: true, new DateOnly(2026, 12, 14)),
            At(schedule, new DateOnly(2026, 12, 25)).OwingAfter(new StatusMark(monday, StatusUpdateValue.AtRisk)));
        foreach (StatusUpdateValue stopping in new[] { StatusUpdateValue.OnHold, StatusUpdateValue.Complete, StatusUpdateValue.Dropped })
            Assert.Null(At(schedule, new DateOnly(2027, 3, 1)).OwingAfter(new StatusMark(monday, stopping)));
    }

    [Fact]
    public void Off_owes_nothing()
    {
        Assert.Null(At(Schedule(StatusCadence.Off), new DateOnly(2027, 3, 1)).OwingAfter(null));
    }

    private StatusSchedule Schedule(StatusCadence cadence) =>
        new(cadence, SET_AT, new WorkingCalendar(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"), _clock));

    private StatusSchedule At(StatusSchedule schedule, DateOnly day)
    {
        _clock.SetUtcNow(new DateTimeOffset(day.ToDateTime(new TimeOnly(6, 0)), TimeSpan.Zero));
        return schedule;
    }
}
