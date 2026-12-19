using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Domain.Tests;

public sealed class RepeatRuleTests
{
    private static readonly DateOnly WEDNESDAY = new(2026, 12, 9);
    private static readonly DayOfWeek[] NO_DAYS = [];

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Every_working_day_falls_on_the_next_working_day_after_the_scheduled_date()
    {
        Repeat repeat = Repeat.Start(new RepeatPattern(RepeatKind.WorkingDays, RepeatUnit.Day, 1, []), WEDNESDAY);

        Assert.Equal(new DateOnly(2026, 12, 10), repeat.NextDate(WEDNESDAY, Riyadh()));
        Assert.Equal(new DateOnly(2026, 12, 13), Repeat.Start(new RepeatPattern(RepeatKind.WorkingDays, RepeatUnit.Day, 1, []), new DateOnly(2026, 12, 10)).NextDate(new DateOnly(2026, 12, 10), Riyadh()));
    }

    [Fact]
    public void A_weekly_pattern_falls_on_the_chosen_weekdays()
    {
        Repeat repeat = Repeat.Start(new RepeatPattern(RepeatKind.Weekly, RepeatUnit.Day, 1, [DayOfWeek.Monday, DayOfWeek.Thursday]), WEDNESDAY);

        Assert.Equal(new DateOnly(2026, 12, 10), repeat.NextDate(WEDNESDAY, Riyadh()));
        Assert.Equal(new DateOnly(2026, 12, 14), repeat.MovedTo(new DateOnly(2026, 12, 10)).NextDate(WEDNESDAY, Riyadh()));
    }

    [Fact]
    public void A_custom_pattern_every_two_weeks_skips_a_week_after_the_last_chosen_weekday()
    {
        Repeat repeat = Repeat.Start(new RepeatPattern(RepeatKind.Custom, RepeatUnit.Week, 2, [DayOfWeek.Sunday, DayOfWeek.Thursday]), new DateOnly(2026, 12, 10));

        Assert.Equal(new DateOnly(2026, 12, 20), repeat.NextDate(WEDNESDAY, Riyadh()));
        Assert.Equal(new DateOnly(2026, 12, 24), repeat.MovedTo(new DateOnly(2026, 12, 20)).NextDate(WEDNESDAY, Riyadh()));
    }

    [Fact]
    public void A_custom_pattern_counts_days_months_and_years()
    {
        Assert.Equal(new DateOnly(2026, 12, 12), Repeat.Start(new RepeatPattern(RepeatKind.Custom, RepeatUnit.Day, 3, []), WEDNESDAY).NextDate(WEDNESDAY, Riyadh()));
        Assert.Equal(new DateOnly(2027, 3, 9), Repeat.Start(new RepeatPattern(RepeatKind.Custom, RepeatUnit.Month, 3, []), WEDNESDAY).NextDate(WEDNESDAY, Riyadh()));
        Assert.Equal(new DateOnly(2028, 12, 9), Repeat.Start(new RepeatPattern(RepeatKind.Custom, RepeatUnit.Year, 2, []), WEDNESDAY).NextDate(WEDNESDAY, Riyadh()));
    }

    [Fact]
    public void A_monthly_pattern_falls_on_the_last_day_of_a_shorter_month_and_comes_back_to_its_day()
    {
        Repeat january = Repeat.Start(new RepeatPattern(RepeatKind.Monthly, RepeatUnit.Day, 1, []), new DateOnly(2027, 1, 31));
        DateOnly february = january.NextDate(WEDNESDAY, Riyadh());

        Assert.Equal(new DateOnly(2027, 2, 28), february);
        Assert.Equal(new DateOnly(2027, 3, 31), january.MovedTo(february).NextDate(WEDNESDAY, Riyadh()));
        Assert.Equal(new DateOnly(2027, 4, 30), Repeat.Start(new RepeatPattern(RepeatKind.Monthly, RepeatUnit.Day, 3, []), new DateOnly(2027, 1, 31)).NextDate(WEDNESDAY, Riyadh()));
    }

    [Fact]
    public void A_monthly_weekday_pattern_keeps_its_week_of_the_month_and_the_fifth_means_the_last()
    {
        Repeat second = Repeat.Start(new RepeatPattern(RepeatKind.MonthlyWeekday, RepeatUnit.Day, 1, []), new DateOnly(2026, 12, 8));
        Assert.Equal(new DateOnly(2027, 1, 12), second.NextDate(WEDNESDAY, Riyadh()));

        Repeat last = Repeat.Start(new RepeatPattern(RepeatKind.MonthlyWeekday, RepeatUnit.Day, 1, []), new DateOnly(2026, 12, 29));
        DateOnly january = last.NextDate(WEDNESDAY, Riyadh());
        Assert.Equal(new DateOnly(2027, 1, 26), january);
        Assert.Equal(new DateOnly(2027, 2, 23), last.MovedTo(january).NextDate(WEDNESDAY, Riyadh()));
    }

    [Fact]
    public void A_yearly_pattern_falls_on_its_date_each_year_and_a_leap_day_on_the_last_of_February_otherwise()
    {
        Assert.Equal(new DateOnly(2027, 12, 9), Repeat.Start(new RepeatPattern(RepeatKind.Yearly, RepeatUnit.Day, 1, []), WEDNESDAY).NextDate(WEDNESDAY, Riyadh()));

        Repeat leap = Repeat.Start(new RepeatPattern(RepeatKind.Yearly, RepeatUnit.Day, 1, []), new DateOnly(2028, 2, 29));
        DateOnly next = leap.NextDate(WEDNESDAY, Riyadh());
        Assert.Equal(new DateOnly(2029, 2, 28), next);
        Assert.Equal(new DateOnly(2030, 2, 28), leap.MovedTo(next).NextDate(WEDNESDAY, Riyadh()));
    }

    [Fact]
    public void A_periodic_pattern_counts_from_the_completion_day_not_the_scheduled_date()
    {
        Repeat repeat = Repeat.Start(new RepeatPattern(RepeatKind.AfterCompletion, RepeatUnit.Day, 10, []), new DateOnly(2026, 12, 1));

        Assert.Equal(new DateOnly(2026, 12, 19), repeat.NextDate(WEDNESDAY, Riyadh()));
    }

    [Fact]
    public void A_fixed_pattern_skips_dates_already_past_and_keeps_its_schedule_when_completed_early()
    {
        Repeat late = Repeat.Start(new RepeatPattern(RepeatKind.Custom, RepeatUnit.Day, 7, []), new DateOnly(2026, 11, 1));
        Assert.Equal(new DateOnly(2026, 12, 13), late.NextDate(WEDNESDAY, Riyadh()));

        Repeat early = Repeat.Start(new RepeatPattern(RepeatKind.Custom, RepeatUnit.Day, 7, []), new DateOnly(2026, 12, 20));
        Assert.Equal(new DateOnly(2026, 12, 27), early.NextDate(WEDNESDAY, Riyadh()));

        Repeat onTheDay = Repeat.Start(new RepeatPattern(RepeatKind.WorkingDays, RepeatUnit.Day, 1, []), WEDNESDAY);
        Assert.Equal(new DateOnly(2026, 12, 10), onTheDay.NextDate(WEDNESDAY, Riyadh()));
    }

    [Fact]
    public void A_fixed_pattern_never_dates_the_copy_on_the_completion_day()
    {
        DateOnly completedOn = new(2026, 12, 9);
        RepeatPattern[] patterns =
        [
            new(RepeatKind.WorkingDays, RepeatUnit.Day, 1, []),
            new(RepeatKind.Weekly, RepeatUnit.Day, 1, [DayOfWeek.Wednesday]),
            new(RepeatKind.Monthly, RepeatUnit.Day, 1, []),
            new(RepeatKind.MonthlyWeekday, RepeatUnit.Day, 1, []),
            new(RepeatKind.Yearly, RepeatUnit.Day, 1, []),
            new(RepeatKind.Custom, RepeatUnit.Day, 7, []),
        ];
        DateOnly[] expected = [new(2026, 12, 10), new(2026, 12, 16), new(2027, 1, 9), new(2027, 1, 13), new(2027, 12, 9), new(2026, 12, 16)];
        DateOnly[] scheduled = [new(2026, 12, 8), new(2026, 12, 2), new(2026, 11, 9), new(2026, 11, 11), new(2025, 12, 9), new(2026, 12, 2)];

        for (int i = 0; i < patterns.Length; i++)
            Assert.Equal(expected[i], Repeat.Start(patterns[i], scheduled[i]).NextDate(completedOn, Riyadh()));
    }

    [Fact]
    public void A_fixed_pattern_completed_before_or_long_after_a_scheduled_day_lands_on_the_next_one()
    {
        Repeat weekly = Repeat.Start(new RepeatPattern(RepeatKind.Weekly, RepeatUnit.Day, 1, [DayOfWeek.Wednesday]), new DateOnly(2026, 12, 16));
        Assert.Equal(new DateOnly(2026, 12, 23), weekly.NextDate(WEDNESDAY, Riyadh()));

        Repeat stale = Repeat.Start(new RepeatPattern(RepeatKind.Weekly, RepeatUnit.Day, 1, [DayOfWeek.Wednesday]), new DateOnly(2026, 6, 3));
        Assert.Equal(new DateOnly(2026, 12, 16), stale.NextDate(WEDNESDAY, Riyadh()));
    }

    [Fact]
    public void Only_a_changed_pattern_differs_from_the_one_a_repeat_has()
    {
        Repeat repeat = Repeat.Start(new RepeatPattern(RepeatKind.Weekly, RepeatUnit.Day, 1, [DayOfWeek.Friday, DayOfWeek.Monday]), new DateOnly(2026, 12, 29));
        Repeat monthly = Repeat.Start(new RepeatPattern(RepeatKind.Monthly, RepeatUnit.Day, 1, []), new DateOnly(2027, 1, 31)).MovedTo(new DateOnly(2027, 2, 28));

        Assert.True(repeat.IsSamePattern(new RepeatPattern(RepeatKind.Weekly, RepeatUnit.Week, 9, [DayOfWeek.Monday, DayOfWeek.Friday])));
        Assert.False(repeat.IsSamePattern(new RepeatPattern(RepeatKind.Weekly, RepeatUnit.Day, 1, [DayOfWeek.Monday])));
        Assert.True(monthly.IsSamePattern(new RepeatPattern(RepeatKind.Monthly, RepeatUnit.Day, 1, NO_DAYS)));
        Assert.False(monthly.IsSamePattern(new RepeatPattern(RepeatKind.Monthly, RepeatUnit.Day, 2, NO_DAYS)));
    }

    [Fact]
    public void Clearing_the_due_date_of_a_repeating_task_stops_its_repeat_and_says_so()
    {
        TaskItem task = new() { DueDate = WEDNESDAY, Repeat = Repeat.Start(new RepeatPattern(RepeatKind.WorkingDays, RepeatUnit.Day, 1, []), WEDNESDAY) };

        DueDateChange moved = task.ChangeDueDate(WEDNESDAY.AddDays(1));
        Assert.False(moved.DidStopRepeat);
        Assert.NotNull(task.Repeat);

        DueDateChange cleared = task.ChangeDueDate(null);
        Assert.True(cleared.DidStopRepeat);
        Assert.Null(task.Repeat);
    }

    [Fact]
    public void A_copy_shifts_its_dates_by_the_same_days_keeps_the_gaps_and_starts_open_and_fresh()
    {
        DateTimeOffset now = new(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);
        TaskItem task = new()
        {
            ProjectId = 4,
            Name = "Report",
            Status = WorkStatus.Done,
            DueDate = WEDNESDAY,
            StartDate = WEDNESDAY.AddDays(-2),
            RequestedDate = WEDNESDAY.AddDays(-1),
            AssigneeId = 7,
            AssigneeTeamId = 3,
            RequesterId = 5,
            SuggestedAssigneeId = 8,
            ManualPushCount = 2,
            OriginalDueDate = WEDNESDAY.AddDays(-4),
        };

        TaskItem copy = task.CopyShiftedBy(7, now);

        Assert.Equal((WorkStatus.ToDo, WEDNESDAY.AddDays(7), WEDNESDAY.AddDays(5), WEDNESDAY.AddDays(6)), (copy.Status, copy.DueDate, copy.StartDate, copy.RequestedDate));
        Assert.Equal((WEDNESDAY.AddDays(7), 0, (long?)7, (long?)5, (long?)null), (copy.OriginalDueDate!.Value, copy.ManualPushCount, copy.AssigneeId, copy.RequesterId, copy.SuggestedAssigneeId));
        Assert.Equal((now, now), (copy.CreatedAt, copy.AssignedAt));
    }

    private WorkingCalendar Riyadh() => new(new CalendarSettings([DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday], "Asia/Riyadh"), _clock);
}
