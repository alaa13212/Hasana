using Hasana.Domain.Calendar;

namespace Hasana.Demo.Seeding;

/// <summary>Turns the demo's days, counted from the reset, into dates and moments of the organisation's work week.</summary>
internal sealed class DemoDays
{
    private const int FIRST_MINUTE = 8 * 60;
    private const int MINUTES_A_DAY = 8 * 60;

    /// <summary>A step that spreads moments over the day and shares no factor with it.</summary>
    private const int SPREAD = 173;

    private readonly WorkingCalendar _calendar;
    private int _taken;

    /// <summary>The moment of the reset, which nothing in the demo is after.</summary>
    public DateTimeOffset Now { get; }

    public DateOnly Today { get; }

    public DemoDays(CalendarSettings settings)
    {
        _calendar = new WorkingCalendar(settings, TimeProvider.System);
        Now = TimeProvider.System.GetUtcNow();
        Today = _calendar.DayOf(Now);
    }

    /// <summary>The date of <paramref name="day" />: the last Working day by then in the past, the next one from then in the future.</summary>
    public DateOnly DateOf(int day)
    {
        DateOnly date = Today.AddDays(day);
        while (!_calendar.IsWorkingDay(date))
            date = date.AddDays(day <= 0 ? -1 : 1);

        return date;
    }

    /// <summary>A moment in the working hours of <paramref name="day" />, another each time.</summary>
    public DateTimeOffset MomentOf(int day)
    {
        int minute = FIRST_MINUTE + _taken++ * SPREAD % MINUTES_A_DAY;
        DateTimeOffset moment = _calendar.StartOf(DateOf(Math.Min(day, 0))).AddMinutes(minute);
        return moment < Now ? moment : Now;
    }
}
