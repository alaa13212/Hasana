using System.Globalization;
using Hasana.Application.Setup;
using Hasana.Domain.Calendar;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Domain.Tests;

/// <summary>The reminders of a goal made on Tuesday 8 December 2026, in a work week from Sunday to Thursday.</summary>
public sealed class GoalRemindersTests
{
    private const int JANUARY = 1;
    private const int FEBRUARY = 2;
    private static readonly DayOfWeek[] MONDAY_TO_FRIDAY = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
    private static readonly DateTimeOffset MADE_AT = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
    private static readonly GoalPeriod NEXT_YEAR = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Year, 1);

    [Theory]
    [InlineData(StatusCadence.Weekly, "2027-01-07")]
    [InlineData(StatusCadence.EveryTwoWeeks, "2027-01-14")]
    [InlineData(StatusCadence.Monthly, "2027-01-31")]
    [InlineData(StatusCadence.Quarterly, "2027-03-31")]
    [InlineData(StatusCadence.Off, "2027-12-30")]
    public void The_first_reminder_of_a_goal_made_ahead_is_the_first_due_day_in_its_period(StatusCadence cadence, string expected)
    {
        GoalReminders reminders = Reminders(cadence);

        Assert.Equal(expected, Days(MADE_AT).First(day => At(reminders, (day, JANUARY)) is not null).ToString("O", null));
    }

    [Theory]
    [InlineData("2026-12-08", null, "2027-01-31")]
    [InlineData("2027-01-31", null, "2027-01-31")]
    [InlineData("2027-02-01", null, "2027-02-28")]
    [InlineData("2027-02-10", "2027-02-02", "2027-03-31")]
    public void The_next_update_of_a_goal_is_due_no_earlier_than_today_whatever_was_missed(string today, string? postedOn, string expected)
    {
        FakeTimeProvider clock = new(new DateTimeOffset(DateOnly.Parse(today, CultureInfo.InvariantCulture), new TimeOnly(6, 0), TimeSpan.Zero));
        WorkingCalendar calendar = new(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"), clock);
        DateTimeOffset? postedAt = postedOn is null ? null : new DateTimeOffset(DateOnly.Parse(postedOn, CultureInfo.InvariantCulture), new TimeOnly(9, 0), TimeSpan.Zero);

        DateOnly? due = (Reminders(StatusCadence.Monthly) with { LatestPostedAt = postedAt }).NextUpdateDue(calendar, JANUARY);

        Assert.Equal(expected, due?.ToString("O", CultureInfo.InvariantCulture));
        Assert.Null(Reminders(StatusCadence.Off).NextUpdateDue(calendar, JANUARY));
    }

    [Fact]
    public void Quarters_follow_the_goal_year()
    {
        GoalReminders reminders = Reminders(StatusCadence.Quarterly) with { UpdateRemindedFor = new DateOnly(2027, 1, 31) };

        Assert.Null(At(reminders, (new DateOnly(2027, 3, 31), FEBRUARY)));
        Assert.Equal(NoticeKind.GoalStatusUpdateDue, At(reminders, (new DateOnly(2027, 4, 29), FEBRUARY)));
    }

    [Fact]
    public void Both_reminders_on_one_day_are_one_and_the_cadence_goes_on_after_the_period()
    {
        GoalReminders reminders = Reminders(StatusCadence.Monthly) with { LatestPostedAt = new DateTimeOffset(2027, 11, 30, 9, 0, 0, TimeSpan.Zero) };

        Assert.Equal(NoticeKind.GoalPeriodEndingWithUpdateDue, At(reminders, (new DateOnly(2027, 12, 30), JANUARY)));
        Assert.Equal(NoticeKind.GoalPeriodEnding, At(reminders with { LatestPostedAt = new DateTimeOffset(2027, 12, 1, 9, 0, 0, TimeSpan.Zero) }, (new DateOnly(2027, 12, 30), JANUARY)));
        reminders = reminders with { UpdateRemindedFor = new DateOnly(2027, 12, 30), PeriodRemindedOf = NEXT_YEAR.EndsOn };
        Assert.Null(At(reminders, (new DateOnly(2027, 12, 31), JANUARY)));
        Assert.Null(At(reminders, (new DateOnly(2028, 1, 30), JANUARY)));
        Assert.Equal(NoticeKind.GoalStatusUpdateDue, At(reminders, (new DateOnly(2028, 1, 31), JANUARY)));
    }

    [Fact]
    public void A_due_day_that_passed_without_its_reminder_is_reminded_of_once_unless_the_reminders_were_set_since()
    {
        GoalReminders reminders = Reminders(StatusCadence.Monthly);
        DateOnly later = new(2027, 2, 10);

        Assert.Equal(NoticeKind.GoalStatusUpdateDue, At(reminders, (later, JANUARY)));
        Assert.Null(At(reminders with { UpdateRemindedFor = new DateOnly(2027, 1, 31) }, (later.AddDays(1), JANUARY)));
        Assert.Null(At(reminders with { LatestPostedAt = new DateTimeOffset(2027, 2, 2, 9, 0, 0, TimeSpan.Zero) }, (later, JANUARY)));
        Assert.Null(At(reminders with { SetAt = new DateTimeOffset(2027, 2, 1, 9, 0, 0, TimeSpan.Zero) }, (later, JANUARY)));
    }

    [Fact]
    public void A_period_without_a_Working_day_is_reminded_of_on_its_first_day()
    {
        GoalReminders reminders = Reminders(StatusCadence.Off) with { Period = GoalPeriod.Between(new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 2)) };

        Assert.Null(At(reminders, (new DateOnly(2026, 12, 31), JANUARY)));
        Assert.Equal(NoticeKind.GoalPeriodEnding, At(reminders, (new DateOnly(2027, 1, 1), JANUARY)));
    }

    [Theory]
    [InlineData(StatusCadence.Weekly, "2027-01-07", "2027-01-08", "2027-01-15")]
    [InlineData(StatusCadence.EveryTwoWeeks, "2027-01-14", "2027-01-15", "2027-01-29")]
    [InlineData(StatusCadence.Monthly, "2027-04-29", "2027-04-30", "2027-05-31")]
    public void A_due_day_another_work_week_moves_inside_its_period_is_not_reminded_of_again_and_the_next_one_is(StatusCadence cadence, string reminded, string moved, string next)
    {
        GoalReminders reminders = Reminders(cadence);
        DateOnly movedTo = Day(moved);
        Assert.Equal(NoticeKind.GoalStatusUpdateDue, At(reminders, (Day(reminded), JANUARY)));

        reminders = reminders with { UpdateRemindedFor = Day(reminded) };

        Assert.All(Enumerable.Range(0, Day(next).DayNumber - movedTo.DayNumber), days => Assert.Null(At(reminders, (movedTo.AddDays(days), JANUARY, MONDAY_TO_FRIDAY))));
        Assert.Equal(NoticeKind.GoalStatusUpdateDue, At(reminders, (Day(next), JANUARY, MONDAY_TO_FRIDAY)));
    }

    [Fact]
    public void The_end_of_a_period_is_not_reminded_of_again_after_another_work_week_moves_its_due_day()
    {
        GoalReminders reminders = Reminders(StatusCadence.Off);
        Assert.Equal(NoticeKind.GoalPeriodEnding, At(reminders, (new DateOnly(2027, 12, 30), JANUARY)));

        reminders = reminders with { PeriodRemindedOf = NEXT_YEAR.EndsOn };

        Assert.Null(At(reminders, (new DateOnly(2027, 12, 31), JANUARY, MONDAY_TO_FRIDAY)));
        Assert.Null(At(reminders, (new DateOnly(2028, 3, 1), JANUARY, MONDAY_TO_FRIDAY)));
    }

    private static DateOnly Day(string text) => DateOnly.Parse(text, CultureInfo.InvariantCulture);

    private static GoalReminders Reminders(StatusCadence cadence) => new(1, null, NEXT_YEAR, cadence, MADE_AT, MADE_AT, null, null, null, null);

    private static IEnumerable<DateOnly> Days(DateTimeOffset from) => Enumerable.Range(0, 2 * 366).Select(DateOnly.FromDateTime(from.UtcDateTime).AddDays);

    /// <summary>The reminder due on a day of the usual work week while goal years start in a month.</summary>
    private static NoticeKind? At(GoalReminders reminders, (DateOnly Day, int YearStartMonth) asked) => At(reminders, (asked.Day, asked.YearStartMonth, SetupForm.DEFAULT_WORK_WEEK));

    /// <summary>As the other, in a given work week.</summary>
    private static NoticeKind? At(GoalReminders reminders, (DateOnly Day, int YearStartMonth, IReadOnlyList<DayOfWeek> WorkWeek) asked)
    {
        FakeTimeProvider clock = new(new DateTimeOffset(asked.Day.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero));
        return reminders.DueToday(new WorkingCalendar(new CalendarSettings(asked.WorkWeek, "Asia/Riyadh"), clock), asked.YearStartMonth)?.Kind;
    }
}
