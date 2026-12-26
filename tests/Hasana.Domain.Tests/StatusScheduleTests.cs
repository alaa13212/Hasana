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
    public void Any_update_in_the_period_counts_and_On_hold_or_Dropped_stops_the_cadence_until_a_later_update()
    {
        StatusSchedule schedule = Schedule(StatusCadence.Weekly);
        DateTimeOffset monday = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);

        Assert.Null(At(schedule, new DateOnly(2026, 12, 18)).OwingAfter(new StatusMark(monday, StatusUpdateValue.AtRisk)));
        Assert.Equal(new StatusOwing(new DateOnly(2026, 12, 24), IsLate: true, IsDueToday: false, new DateOnly(2026, 12, 14)),
            At(schedule, new DateOnly(2026, 12, 25)).OwingAfter(new StatusMark(monday, StatusUpdateValue.AtRisk)));
        foreach (StatusUpdateValue stopping in new[] { StatusUpdateValue.OnHold, StatusUpdateValue.Dropped })
            Assert.Null(At(schedule, new DateOnly(2027, 3, 1)).OwingAfter(new StatusMark(monday, stopping)));
    }

    [Fact]
    public void An_imported_Complete_update_stops_the_cadence_unless_the_project_was_reopened_since()
    {
        StatusMark imported = new(SET_AT.AddDays(-30), StatusUpdateValue.Complete, IsImported: true);
        DateOnly late = new(2026, 12, 18);
        Project reopened = Delivery();
        reopened.Complete(null, SET_AT);
        reopened.Reopen(SET_AT);

        Assert.Null(At(StatusSchedule.Of(Delivery(), Calendar()), late).OwingAfter(imported));
        Assert.Equal(new StatusOwing(new DateOnly(2026, 12, 17), IsLate: true, IsDueToday: false, SET_ON), At(StatusSchedule.Of(reopened, Calendar()), late).OwingAfter(imported));
        Assert.NotNull(At(StatusSchedule.Of(Delivery(), Calendar()), late).OwingAfter(imported with { IsImported = false }));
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

    [Fact]
    public void A_completed_or_archived_project_owes_nothing()
    {
        Project completed = Delivery();
        completed.Complete(1, SET_AT);
        Project archived = Delivery();
        archived.Archive();
        DateOnly late = new(2026, 12, 18);

        Assert.Equal(new StatusOwing(new DateOnly(2026, 12, 17), IsLate: true, IsDueToday: false, SET_ON), At(StatusSchedule.Of(Delivery(), Calendar()), late).OwingAfter(null));
        Assert.All(new[] { completed, archived }, project => Assert.Null(At(StatusSchedule.Of(project, Calendar()), late).OwingAfter(null)));
    }

    [Fact]
    public void Reopening_or_bringing_back_a_project_starts_its_cadence_over_as_for_a_new_project()
    {
        DateTimeOffset restartAt = new(2027, 1, 6, 9, 0, 0, TimeSpan.Zero);
        StatusMark completing = new(SET_AT.AddDays(1), StatusUpdateValue.Complete);
        Project reopened = Delivery();
        reopened.StatusLateCarriedFor = new DateOnly(2026, 12, 3);
        reopened.Complete(1, completing.PostedAt);
        reopened.Reopen(restartAt);
        Project broughtBack = Delivery();
        broughtBack.StatusLateCarriedFor = new DateOnly(2026, 12, 3);
        broughtBack.Archive();
        broughtBack.Unarchive(restartAt);

        StatusSchedule reopenedSchedule = StatusSchedule.Of(reopened, Calendar());
        StatusSchedule broughtBackSchedule = StatusSchedule.Of(broughtBack, Calendar());

        Assert.Null(At(reopenedSchedule, new DateOnly(2027, 1, 13)).OwingAfter(completing));
        Assert.Null(broughtBackSchedule.OwingAfter(null));
        StatusOwing due = new(new DateOnly(2027, 1, 14), IsLate: false, IsDueToday: true, new DateOnly(2027, 1, 6));
        Assert.Equal(due, At(reopenedSchedule, new DateOnly(2027, 1, 14)).OwingAfter(completing));
        Assert.Equal(due, broughtBackSchedule.OwingAfter(null));
    }

    [Fact]
    public void The_next_update_is_due_in_the_first_period_without_one_and_a_missed_one_comes_first()
    {
        StatusSchedule schedule = Schedule(StatusCadence.Weekly);
        StatusMark tuesday = new(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero), StatusUpdateValue.OnTrack);

        Assert.Equal(new StatusDue(new DateOnly(2026, 12, 17), IsLate: false), schedule.NextAfter(null));
        Assert.Equal(new StatusDue(new DateOnly(2026, 12, 24), IsLate: false), At(schedule, new DateOnly(2026, 12, 15)).NextAfter(tuesday));
        Assert.Equal(new StatusDue(new DateOnly(2026, 12, 17), IsLate: false), At(schedule, new DateOnly(2026, 12, 17)).NextAfter(null));
        Assert.Equal(new StatusDue(new DateOnly(2026, 12, 17), IsLate: true), At(schedule, new DateOnly(2026, 12, 18)).NextAfter(null));
        Assert.Null(schedule.NextAfter(tuesday with { Value = StatusUpdateValue.OnHold }));
        Assert.Null(Schedule(StatusCadence.Off).NextAfter(null));
    }

    private static Project Delivery() => new() { Kind = ProjectKind.Delivery, StatusCadence = StatusCadence.Weekly, StatusCadenceSetAt = SET_AT };

    private StatusSchedule Schedule(StatusCadence cadence) => new(cadence, SET_AT, Calendar());

    private WorkingCalendar Calendar() => new(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"), _clock);

    private StatusSchedule At(StatusSchedule schedule, DateOnly day)
    {
        _clock.SetUtcNow(new DateTimeOffset(day.ToDateTime(new TimeOnly(6, 0)), TimeSpan.Zero));
        return schedule;
    }
}
