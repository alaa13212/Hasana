using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Domain.Tests;

public sealed class ShiftPullTests
{
    private static readonly DateOnly MONDAY = new(2026, 12, 14);
    private static readonly DateOnly TUESDAY = new(2026, 12, 15);
    private static readonly DateOnly WEDNESDAY = new(2026, 12, 16);
    private static readonly DateOnly THURSDAY = new(2026, 12, 17);
    private static readonly DateOnly NEXT_SUNDAY = new(2026, 12, 20);

    private static readonly WorkingCalendar CALENDAR =
        new(new CalendarSettings([DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday], "Asia/Riyadh"), new FakeTimeProvider());

    [Fact]
    public void Start_to_start_follows_the_blocking_tasks_Start_date_and_ignores_its_Due_date()
    {
        ShiftPull started = new(DependencyType.StartToStart, new TaskSpan(MONDAY, WEDNESDAY), new TaskSpan(WEDNESDAY, THURSDAY), new TaskSpan(TUESDAY, WEDNESDAY));
        ShiftPull onlyDue = new(DependencyType.StartToStart, new TaskSpan(MONDAY, WEDNESDAY), new TaskSpan(MONDAY, THURSDAY), new TaskSpan(TUESDAY, WEDNESDAY));

        Assert.Equal((1, 2, 1), (started.WorkingDays(ShiftMode.ConsumeBuffer, CALENDAR), started.WorkingDays(ShiftMode.MaintainBuffer, CALENDAR), started.OverlapDays(CALENDAR)));
        Assert.Equal(0, onlyDue.WorkingDays(ShiftMode.MaintainBuffer, CALENDAR));
    }

    [Fact]
    public void Finish_to_finish_keeps_the_blocked_Due_date_no_earlier_than_the_blocking_one_across_the_weekend()
    {
        ShiftPull finished = new(DependencyType.FinishToFinish, new TaskSpan(MONDAY, WEDNESDAY), new TaskSpan(MONDAY, NEXT_SUNDAY), new TaskSpan(TUESDAY, THURSDAY));
        ShiftPull onlyStart = new(DependencyType.FinishToFinish, new TaskSpan(MONDAY, WEDNESDAY), new TaskSpan(TUESDAY, WEDNESDAY), new TaskSpan(TUESDAY, TUESDAY));

        Assert.Equal((1, 2), (finished.WorkingDays(ShiftMode.ConsumeBuffer, CALENDAR), finished.WorkingDays(ShiftMode.MaintainBuffer, CALENDAR)));
        Assert.Equal(0, onlyStart.WorkingDays(ShiftMode.ConsumeBuffer, CALENDAR));
    }

    [Fact]
    public void Start_to_finish_keeps_the_blocked_Due_date_no_earlier_than_the_blocking_Start_date()
    {
        ShiftPull later = new(DependencyType.StartToFinish, new TaskSpan(MONDAY, THURSDAY), new TaskSpan(THURSDAY, NEXT_SUNDAY), new TaskSpan(MONDAY, WEDNESDAY));
        ShiftPull clear = new(DependencyType.StartToFinish, new TaskSpan(MONDAY, THURSDAY), new TaskSpan(TUESDAY, NEXT_SUNDAY), new TaskSpan(MONDAY, WEDNESDAY));

        Assert.Equal((1, 3), (later.WorkingDays(ShiftMode.ConsumeBuffer, CALENDAR), later.WorkingDays(ShiftMode.MaintainBuffer, CALENDAR)));
        Assert.Equal((0, 1, 0), (clear.WorkingDays(ShiftMode.ConsumeBuffer, CALENDAR), clear.WorkingDays(ShiftMode.MaintainBuffer, CALENDAR), clear.OverlapDays(CALENDAR)));
    }

    [Fact]
    public void A_newly_linked_blocking_task_moves_its_blocked_task_only_out_of_the_overlap_whatever_the_mode()
    {
        ShiftPull linked = new(DependencyType.FinishToStart, null, new TaskSpan(MONDAY, WEDNESDAY), new TaskSpan(TUESDAY, WEDNESDAY));

        Assert.Equal((2, 2), (linked.WorkingDays(ShiftMode.ConsumeBuffer, CALENDAR), linked.WorkingDays(ShiftMode.MaintainBuffer, CALENDAR)));
    }

    [Theory]
    [InlineData(DependencyType.FinishToStart)]
    [InlineData(DependencyType.FinishToFinish)]
    public void Dates_break_a_dependency_on_a_task_that_ends_on_the_calendars_last_day(DependencyType type)
    {
        ShiftPull endless = new(type, null, new TaskSpan(MONDAY, DateOnly.MaxValue), new TaskSpan(TUESDAY, WEDNESDAY));
        ShiftPull met = new(type, null, new TaskSpan(MONDAY, MONDAY), new TaskSpan(TUESDAY, WEDNESDAY));

        Assert.True(endless.IsOverlapping(CALENDAR));
        Assert.False(met.IsOverlapping(CALENDAR));
    }

    [Fact]
    public void Finish_to_start_with_no_Working_day_left_after_the_blocking_task_counts_as_an_overlap()
    {
        TaskSpan lastFriday = new(DateOnly.MaxValue, DateOnly.MaxValue);
        ShiftPull thursday = new(DependencyType.FinishToStart, null, new TaskSpan(MONDAY, DateOnly.MaxValue.AddDays(-1)), lastFriday);
        ShiftPull friday = new(DependencyType.FinishToStart, null, lastFriday, lastFriday);
        ShiftPull wednesday = new(DependencyType.FinishToStart, null, new TaskSpan(MONDAY, DateOnly.MaxValue.AddDays(-2)), new TaskSpan(DateOnly.MaxValue.AddDays(-1), DateOnly.MaxValue));

        Assert.Equal((true, 1), (thursday.IsOverlapping(CALENDAR), thursday.OverlapDays(CALENDAR)));
        Assert.Equal((true, 1), (friday.IsOverlapping(CALENDAR), friday.OverlapDays(CALENDAR)));
        Assert.Equal((false, 0), (wednesday.IsOverlapping(CALENDAR), wednesday.OverlapDays(CALENDAR)));
    }

    [Fact]
    public void A_task_that_starts_on_the_days_off_after_its_blocking_task_ends_still_breaks_finish_to_start()
    {
        ShiftPull weekend = new(DependencyType.FinishToStart, null, new TaskSpan(MONDAY, THURSDAY), new TaskSpan(THURSDAY.AddDays(1), NEXT_SUNDAY));

        Assert.True(weekend.IsOverlapping(CALENDAR));
        Assert.Equal(1, weekend.OverlapDays(CALENDAR));
    }
}
