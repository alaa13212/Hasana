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
        Assert.Equal(new StatusOwing(new DateOnly(2026, 12, 17), IsLate: false, IsDueToday: true, SET_ON), At(schedule, new DateOnly(2026, 12, 17)).OwingAfter(null));
        Assert.Equal(new StatusOwing(new DateOnly(2026, 12, 17), IsLate: true, IsDueToday: false, SET_ON), At(schedule, new DateOnly(2026, 12, 18)).OwingAfter(null));
        Assert.Equal(new StatusOwing(new DateOnly(2026, 12, 24), IsLate: true, IsDueToday: false, SET_ON), At(schedule, new DateOnly(2026, 12, 26)).OwingAfter(null));
    }

    [Fact]
    public void A_due_day_while_late_is_still_due_today()
    {
        StatusSchedule schedule = Schedule(StatusCadence.Weekly);

        Assert.Equal(new StatusOwing(new DateOnly(2026, 12, 17), IsLate: true, IsDueToday: true, SET_ON), At(schedule, new DateOnly(2026, 12, 24)).OwingAfter(null));
    }

    [Fact]
    public void Every_two_weeks_counts_fortnights_from_the_week_the_cadence_was_set()
    {
        StatusSchedule schedule = Schedule(StatusCadence.EveryTwoWeeks);
        StatusMark newYear = new(new DateTimeOffset(2027, 1, 1, 9, 0, 0, TimeSpan.Zero), StatusUpdateValue.OnTrack);

        Assert.Null(At(schedule, new DateOnly(2026, 12, 17)).OwingAfter(null));
        Assert.Null(At(schedule, new DateOnly(2026, 12, 24)).OwingAfter(null));
        Assert.Equal(new StatusOwing(new DateOnly(2026, 12, 31), IsLate: false, IsDueToday: true, SET_ON), At(schedule, new DateOnly(2026, 12, 31)).OwingAfter(null));
        Assert.Null(At(schedule, new DateOnly(2027, 1, 7)).OwingAfter(newYear));
        Assert.Equal(new StatusOwing(new DateOnly(2027, 1, 14), IsLate: false, IsDueToday: true, new DateOnly(2027, 1, 1)), At(schedule, new DateOnly(2027, 1, 14)).OwingAfter(newYear));
    }

    [Fact]
    public void A_monthly_update_is_due_on_the_last_Working_day_of_the_month()
    {
        StatusSchedule schedule = Schedule(StatusCadence.Monthly);
        StatusMark march = new(new DateTimeOffset(2027, 3, 15, 9, 0, 0, TimeSpan.Zero), StatusUpdateValue.OnTrack);

        Assert.Null(At(schedule, new DateOnly(2026, 12, 31)).OwingAfter(null));
        Assert.Equal(new StatusOwing(new DateOnly(2027, 1, 31), IsLate: true, IsDueToday: false, SET_ON), At(schedule, new DateOnly(2027, 2, 1)).OwingAfter(null));
        Assert.Null(At(schedule, new DateOnly(2027, 4, 28)).OwingAfter(march));
        Assert.Equal(new StatusOwing(new DateOnly(2027, 4, 29), IsLate: false, IsDueToday: true, new DateOnly(2027, 3, 15)), At(schedule, new DateOnly(2027, 4, 29)).OwingAfter(march));
        Assert.Equal(new StatusOwing(new DateOnly(2027, 4, 29), IsLate: true, IsDueToday: false, new DateOnly(2027, 3, 15)), At(schedule, new DateOnly(2027, 4, 30)).OwingAfter(march));
    }

    [Fact]
    public void Any_update_in_the_period_counts_and_a_stopping_status_stops_the_cadence_until_a_later_update()
    {
        StatusSchedule schedule = Schedule(StatusCadence.Weekly);
        DateTimeOffset monday = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);

        Assert.Null(At(schedule, new DateOnly(2026, 12, 18)).OwingAfter(new StatusMark(monday, StatusUpdateValue.AtRisk)));
        Assert.Equal(new StatusOwing(new DateOnly(2026, 12, 24), IsLate: true, IsDueToday: false, new DateOnly(2026, 12, 14)),
            At(schedule, new DateOnly(2026, 12, 25)).OwingAfter(new StatusMark(monday, StatusUpdateValue.AtRisk)));
        foreach (StatusUpdateValue stopping in new[] { StatusUpdateValue.OnHold, StatusUpdateValue.Complete, StatusUpdateValue.Dropped })
            Assert.Null(At(schedule, new DateOnly(2027, 3, 1)).OwingAfter(new StatusMark(monday, stopping)));
    }

    [Fact]
    public void A_late_update_carried_over_a_cadence_change_is_owed_until_a_later_update_and_then_the_new_cadence_applies()
    {
        DateOnly carried = new(2026, 12, 3);
        StatusSchedule schedule = new(StatusCadence.Monthly, SET_AT, Calendar()) { LateCarriedFor = carried };
        StatusMark before = new(SET_AT.AddHours(-1), StatusUpdateValue.OnTrack);
        StatusMark after = new(SET_AT.AddHours(1), StatusUpdateValue.OnTrack);

        Assert.Equal(new StatusOwing(carried, IsLate: true, IsDueToday: false, carried), At(schedule, new DateOnly(2026, 12, 10)).OwingAfter(before));
        Assert.Null(At(schedule, new DateOnly(2026, 12, 10)).OwingAfter(after));
        Assert.Equal(new StatusOwing(new DateOnly(2027, 1, 31), IsLate: true, IsDueToday: false, SET_ON), At(schedule, new DateOnly(2027, 2, 1)).OwingAfter(after));
    }

    [Fact]
    public void Off_owes_nothing()
    {
        Assert.Null(At(Schedule(StatusCadence.Off), new DateOnly(2027, 3, 1)).OwingAfter(null));
    }

    private StatusSchedule Schedule(StatusCadence cadence) => new(cadence, SET_AT, Calendar());

    private WorkingCalendar Calendar() => new(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"), _clock);

    private StatusSchedule At(StatusSchedule schedule, DateOnly day)
    {
        _clock.SetUtcNow(new DateTimeOffset(day.ToDateTime(new TimeOnly(6, 0)), TimeSpan.Zero));
        return schedule;
    }
}
