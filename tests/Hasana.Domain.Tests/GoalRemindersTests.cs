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

    [Fact]
    public void Quarters_follow_the_goal_year()
    {
        GoalReminders reminders = Reminders(StatusCadence.Quarterly) with { RemindedOn = new DateOnly(2027, 1, 31) };

        Assert.Null(At(reminders, (new DateOnly(2027, 3, 31), FEBRUARY)));
        Assert.Equal(NoticeKind.GoalStatusUpdateDue, At(reminders, (new DateOnly(2027, 4, 29), FEBRUARY)));
    }

    [Fact]
    public void Both_reminders_on_one_day_are_one_and_the_cadence_goes_on_after_the_period()
    {
        GoalReminders reminders = Reminders(StatusCadence.Monthly) with { LatestPostedAt = new DateTimeOffset(2027, 11, 30, 9, 0, 0, TimeSpan.Zero) };

        Assert.Equal(NoticeKind.GoalPeriodEndingWithUpdateDue, At(reminders, (new DateOnly(2027, 12, 30), JANUARY)));
        Assert.Equal(NoticeKind.GoalPeriodEnding, At(reminders with { LatestPostedAt = new DateTimeOffset(2027, 12, 1, 9, 0, 0, TimeSpan.Zero) }, (new DateOnly(2027, 12, 30), JANUARY)));
        reminders = reminders with { RemindedOn = new DateOnly(2027, 12, 30) };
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
        Assert.Null(At(reminders with { RemindedOn = later }, (later.AddDays(1), JANUARY)));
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

    private static GoalReminders Reminders(StatusCadence cadence) => new(1, null, NEXT_YEAR, cadence, MADE_AT, MADE_AT, null, null);

    private static IEnumerable<DateOnly> Days(DateTimeOffset from) => Enumerable.Range(0, 2 * 366).Select(DateOnly.FromDateTime(from.UtcDateTime).AddDays);

    /// <summary>The reminder due on a day while goal years start in a month.</summary>
    private static NoticeKind? At(GoalReminders reminders, (DateOnly Day, int YearStartMonth) asked)
    {
        FakeTimeProvider clock = new(new DateTimeOffset(asked.Day.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero));
        return reminders.DueToday(new WorkingCalendar(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"), clock), asked.YearStartMonth);
    }
}
