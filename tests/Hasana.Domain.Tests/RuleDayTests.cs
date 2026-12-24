using Hasana.Application.Setup;
using Hasana.Domain.Calendar;
using Hasana.Domain.Rules;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Domain.Tests;

public sealed class RuleDayTests
{
    private static readonly DateOnly FIRST = new(2026, 12, 6);

    [Theory]
    [InlineData(0, RuleDayUnit.Days)]
    [InlineData(-4, RuleDayUnit.Days)]
    [InlineData(4, RuleDayUnit.Days)]
    [InlineData(-1, RuleDayUnit.WorkingDays)]
    [InlineData(-6, RuleDayUnit.WorkingDays)]
    [InlineData(1, RuleDayUnit.WorkingDays)]
    [InlineData(6, RuleDayUnit.WorkingDays)]
    public void The_dates_reaching_some_days_are_exactly_those_counted_to_one_of_them(int offset, RuleDayUnit unit)
    {
        WorkingCalendar calendar = Calendar();
        RuleDay day = new(offset, unit);
        List<DateOnly> dates = Enumerable.Range(-60, 120).Select(FIRST.AddDays).ToList();

        for (int start = 0; start < WorkingCalendar.DAYS_IN_WEEK; start++)
        {
            for (int length = 0; length < 3; length++)
            {
                DaySpan days = new(FIRST.AddDays(start), FIRST.AddDays(start + length));

                DaySpan reaching = day.DatesReaching(days, calendar);

                Assert.Equal(dates.Where(date => days.Contains(day.From(date, calendar))), dates.Where(reaching.Contains));
            }
        }
    }

    [Fact]
    public void Working_days_before_a_date_skip_the_days_outside_the_work_week()
    {
        Assert.Equal(new DateOnly(2026, 12, 10), new RuleDay(-1, RuleDayUnit.WorkingDays).From(new DateOnly(2026, 12, 13), Calendar()));
        Assert.Equal(new DateOnly(2026, 12, 12), new RuleDay(-1, RuleDayUnit.Days).From(new DateOnly(2026, 12, 13), Calendar()));
    }

    private static WorkingCalendar Calendar() => new(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"), new FakeTimeProvider());
}
