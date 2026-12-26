using Hasana.Domain.Calendar;
using Hasana.Domain.Reviews;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Domain.Tests;

public sealed class ReminderWindowTests
{
    /// <summary>How far on either side of today the dates tried lie, past the longest gap between two working days.</summary>
    private const int REACH = 2 * WorkingCalendar.DAYS_IN_WEEK;

    private static readonly DateTimeOffset NOW = new(2026, 12, 8, 21, 30, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("Asia/Riyadh")]
    [InlineData("Pacific/Kiritimati")]
    [InlineData("America/Los_Angeles")]
    public void A_date_has_a_window_exactly_up_to_the_latest_one_in_every_work_week_on_every_day(string timeZone)
    {
        DayOfWeek[] week = Enum.GetValues<DayOfWeek>();
        for (int days = 1; days < 1 << week.Length; days++)
        {
            DayOfWeek[] worked = week.Where(day => (days & (1 << (int)day)) != 0).ToArray();
            for (int step = 0; step < WorkingCalendar.DAYS_IN_WEEK; step++)
            {
                WorkingCalendar calendar = new(new CalendarSettings(worked, timeZone), new FakeTimeProvider(NOW.AddDays(step)));
                DateOnly latest = ReminderWindow.LatestDate(calendar);
                Assert.All(Enumerable.Range(-REACH, 2 * REACH + 1).Select(calendar.Today.AddDays), date => Assert.Equal(date <= latest, ReminderWindow.Of(date, calendar) is not null));
            }
        }
    }
}
