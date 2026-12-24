using System.Globalization;
using Hasana.Domain.Goals;

namespace Hasana.Domain.Tests;

public sealed class GoalPeriodTests
{
    [Theory]
    [InlineData(GoalPeriodKind.Year, 1, "2027-01-01", "2027-12-31")]
    [InlineData(GoalPeriodKind.Half, 1, "2027-01-01", "2027-06-30")]
    [InlineData(GoalPeriodKind.Half, 2, "2027-07-01", "2027-12-31")]
    [InlineData(GoalPeriodKind.Quarter, 1, "2027-01-01", "2027-03-31")]
    [InlineData(GoalPeriodKind.Quarter, 4, "2027-10-01", "2027-12-31")]
    public void A_named_period_covers_its_part_of_the_goal_year(GoalPeriodKind kind, int number, string startsOn, string endsOn)
    {
        GoalPeriod period = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(kind, number);

        Assert.Equal((Day(startsOn), Day(endsOn)), (period.StartsOn, period.EndsOn));
        Assert.Equal(new DateOnly(2027, 1, 1), period.Year?.StartsOn);
    }

    [Fact]
    public void A_period_keeps_the_goal_year_it_is_in_when_it_runs_into_the_next_calendar_year()
    {
        GoalPeriod period = new GoalYear(new DateOnly(2026, 4, 1)).PeriodOf(GoalPeriodKind.Quarter, 4);

        Assert.Equal((new DateOnly(2027, 1, 1), new DateOnly(2027, 3, 31)), (period.StartsOn, period.EndsOn));
        Assert.Equal(new DateOnly(2026, 4, 1), period.Year?.StartsOn);
    }

    [Theory]
    [InlineData("2027-02-10", 1, 1, "2027-01-01")]
    [InlineData("2027-02-10", 4, 4, "2026-04-01")]
    [InlineData("2027-04-01", 4, 1, "2027-04-01")]
    [InlineData("2026-12-31", 12, 1, "2026-12-01")]
    [InlineData("2026-11-30", 12, 4, "2025-12-01")]
    public void The_quarter_of_a_day_counts_from_the_month_goal_years_start(string day, int yearStartMonth, int quarter, string yearStartsOn)
    {
        GoalPeriod period = GoalYear.Of(Day(day), yearStartMonth).QuarterOf(Day(day));

        Assert.Equal((GoalPeriodKind.Quarter, quarter, (DateOnly?)Day(yearStartsOn)), (period.Kind, period.Number, period.Year?.StartsOn));
    }

    [Fact]
    public void A_period_is_past_the_day_after_its_last()
    {
        GoalPeriod period = GoalPeriod.Between(new DateOnly(2027, 1, 5), new DateOnly(2027, 2, 9));

        Assert.False(period.IsPastOn(new DateOnly(2027, 2, 9)));
        Assert.True(period.IsPastOn(new DateOnly(2027, 2, 10)));
    }

    [Theory]
    [InlineData(GoalPeriodKind.Quarter, 2, "2027-04-01", "2027-06-30", true)]
    [InlineData(GoalPeriodKind.Custom, 0, "2027-04-01", "2027-04-01", true)]
    [InlineData(GoalPeriodKind.Custom, 0, "2027-04-02", "2027-04-01", false)]
    [InlineData(GoalPeriodKind.Custom, 1, "2027-04-01", "2027-04-02", false)]
    [InlineData(GoalPeriodKind.Quarter, 5, "2027-04-01", "2027-06-30", false)]
    [InlineData(GoalPeriodKind.Quarter, 0, "2027-04-01", "2027-06-30", false)]
    [InlineData(GoalPeriodKind.Quarter, 2, "2027-04-02", "2027-06-30", false)]
    [InlineData(GoalPeriodKind.Half, 2, "2027-04-01", "2027-06-30", false)]
    [InlineData(GoalPeriodKind.Year, 1, "9999-01-01", "9999-12-31", false)]
    [InlineData((GoalPeriodKind)9, 1, "2027-01-01", "2027-12-31", false)]
    public void A_period_is_consistent_when_its_dates_are_those_its_kind_and_number_say(GoalPeriodKind kind, int number, string startsOn, string endsOn, bool isConsistent) =>
        Assert.Equal(isConsistent, new GoalPeriod(kind, number, Day(startsOn), Day(endsOn)).IsConsistent);

    private static DateOnly Day(string isoDate) => DateOnly.Parse(isoDate, CultureInfo.InvariantCulture);
}
