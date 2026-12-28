namespace Hasana.Domain.Calendar;

/// <summary>Working days in the organisation's work week and time zone.</summary>
public sealed class WorkingCalendar
{
    /// <summary>The days in a week.</summary>
    public const int DAYS_IN_WEEK = 7;

    /// <summary>The fewest working days something past its date counts as late.</summary>
    public const int LEAST_LATE_DAYS = 1;

    private readonly TimeProvider _clock;
    private readonly HashSet<DayOfWeek> _workWeek;
    private readonly TimeZoneInfo _timeZone;

    /// <summary>The moment it is now, in UTC.</summary>
    public DateTimeOffset Now => _clock.GetUtcNow();

    /// <summary>The date it is now in the organisation's time zone.</summary>
    public DateOnly Today => DayOf(_clock.GetUtcNow());

    /// <summary>The time of day it is now in the organisation's time zone.</summary>
    public TimeOnly TimeOfDay => TimeOnly.FromDateTime(LocalTimeOf(_clock.GetUtcNow()));

    /// <summary>The IANA name of the organisation's time zone.</summary>
    public string TimeZoneId => _timeZone.Id;

    public WorkingCalendar(CalendarSettings settings, TimeProvider clock)
    {
        if (settings.WorkWeek.Count == 0)
            throw new ArgumentException("A work week needs at least one day.", nameof(settings));

        _clock = clock;
        _workWeek = settings.WorkWeek.ToHashSet();
        _timeZone = TimeZoneInfo.FindSystemTimeZoneById(settings.TimeZone);
    }

    /// <summary>The last day of the week that starts on <paramref name="first" />.</summary>
    public static DateOnly EndOfWeek(DateOnly first) => first.AddDays(DAYS_IN_WEEK - 1);

    /// <summary>Whether <paramref name="day" /> is a day of the work week; holidays and personal leave still count.</summary>
    public bool IsWorkingDay(DateOnly day) => _workWeek.Contains(day.DayOfWeek);

    /// <summary>The date <paramref name="moment" /> falls on in the organisation's time zone.</summary>
    public DateOnly DayOf(DateTimeOffset moment) => DateOnly.FromDateTime(LocalTimeOf(moment));

    /// <summary>The date and time of day of <paramref name="moment" /> in the organisation's time zone.</summary>
    public DateTime LocalTimeOf(DateTimeOffset moment) => TimeZoneInfo.ConvertTime(moment, _timeZone).DateTime;

    /// <summary>The moment <paramref name="day" /> begins in the organisation's time zone, in UTC, no earlier than the calendar's first moment.</summary>
    public DateTimeOffset StartOf(DateOnly day)
    {
        DateTime midnight = day.ToDateTime(TimeOnly.MinValue);
        TimeSpan offset = _timeZone.GetUtcOffset(midnight);
        return midnight - DateTime.MinValue < offset ? DateTimeOffset.MinValue : new DateTimeOffset(midnight, offset).ToUniversalTime();
    }

    /// <summary>The last working day before <paramref name="day" />.</summary>
    public DateOnly WorkingDayBefore(DateOnly day)
    {
        DateOnly before = day.AddDays(-1);
        while (!IsWorkingDay(before))
            before = before.AddDays(-1);

        return before;
    }

    /// <summary>The last working day from <paramref name="first" /> to <paramref name="last" />; <paramref name="first" /> when none of them is one.</summary>
    public DateOnly LastWorkingDayWithin(DateOnly first, DateOnly last)
    {
        DateOnly day = last;
        while (day > first && !IsWorkingDay(day))
            day = day.AddDays(-1);

        return day;
    }

    /// <summary>The first working day after <paramref name="day" />; null when the calendar ends before one.</summary>
    public DateOnly? WorkingDayAfter(DateOnly day)
    {
        while (day < DateOnly.MaxValue)
        {
            day = day.AddDays(1);
            if (IsWorkingDay(day))
                return day;
        }

        return null;
    }

    /// <summary>
    ///     The <paramref name="count" />th working day after <paramref name="from" />; <paramref name="from" /> itself,
    ///     working day or not, when <paramref name="count" /> is zero.
    /// </summary>
    public DateOnly AddWorkingDays(DateOnly from, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        DateOnly day = from;
        for (int counted = 0; counted < count;)
        {
            day = day.AddDays(1);
            if (IsWorkingDay(day))
                counted++;
        }

        return day;
    }

    /// <summary>
    ///     The <paramref name="count" />th working day before <paramref name="from" />; <paramref name="from" /> itself,
    ///     working day or not, when <paramref name="count" /> is zero.
    /// </summary>
    public DateOnly SubtractWorkingDays(DateOnly from, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        DateOnly day = from;
        for (int counted = 0; counted < count; counted++)
            day = WorkingDayBefore(day);

        return day;
    }

    /// <summary>
    ///     The working days after <paramref name="start" /> up to and including <paramref name="end" />; none when
    ///     <paramref name="end" /> is not after <paramref name="start" />.
    /// </summary>
    public int WorkingDaysBetween(DateOnly start, DateOnly end)
    {
        int count = 0;
        for (DateOnly day = start; day < end;)
        {
            day = day.AddDays(1);
            if (IsWorkingDay(day))
                count++;
        }

        return count;
    }

    /// <summary>About how many working days <paramref name="days" /> days in a row hold: at least one, but none for no days.</summary>
    public int WorkingDaysAmong(int days)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(days);
        return days == 0 ? 0 : Math.Max(1, (int)Math.Round((decimal)days * _workWeek.Count / DAYS_IN_WEEK, MidpointRounding.AwayFromZero));
    }

    /// <summary>The exact time from <paramref name="start" /> to <paramref name="end" /> without the days outside the work week.</summary>
    public TimeSpan TimeOnWorkingDays(DateTimeOffset start, DateTimeOffset end)
    {
        TimeSpan time = TimeSpan.Zero;
        for (DateTimeOffset from = start; from < end;)
        {
            DateOnly day = DayOf(from);
            DateTimeOffset nextDay = StartOf(day.AddDays(1));
            DateTimeOffset to = nextDay < end ? nextDay : end;
            if (IsWorkingDay(day))
                time += to - from;

            from = to;
        }

        return time;
    }

    /// <summary>The moment before which something entered to have waited longer than <paramref name="count" /> working days by today.</summary>
    public DateTimeOffset WaitedLongerThan(int count)
    {
        DateOnly day = Today;
        for (int counted = 0; counted <= count; day = day.AddDays(-1))
        {
            if (IsWorkingDay(day))
                counted++;
        }

        return StartOf(day.AddDays(1));
    }

    /// <summary>Whether <paramref name="due" /> has ended in the organisation's time zone.</summary>
    public bool IsLate(DateOnly due) => Today > due;

    /// <summary>
    ///     The working days <paramref name="day" /> lies past <paramref name="due" />: at least <see cref="LEAST_LATE_DAYS" /> once
    ///     <paramref name="due" /> has ended, and 0 until then.
    /// </summary>
    public int DaysLate(DateOnly due, DateOnly day) => day <= due ? 0 : Math.Max(LEAST_LATE_DAYS, WorkingDaysBetween(due, day));

    /// <summary>
    ///     The first day of the week <paramref name="day" /> falls in: the working day after the longest run of days off,
    ///     Sunday when every day is worked.
    /// </summary>
    public DateOnly StartOfWeek(DateOnly day)
    {
        DayOfWeek first = Enum.GetValues<DayOfWeek>().Where(_workWeek.Contains).OrderByDescending(DaysOffBefore).First();
        return day.AddDays(-(((int)day.DayOfWeek - (int)first + DAYS_IN_WEEK) % DAYS_IN_WEEK));
    }

    /// <summary>The first working day of next week in the organisation's time zone.</summary>
    public DateOnly FirstWorkingDayOfNextWeek() => AddWorkingDays(EndOfWeek(StartOfWeek(Today)), 1);

    /// <summary>The last working day of the current week in the organisation's time zone.</summary>
    public DateOnly LastWorkingDayOfWeek()
    {
        DateOnly today = Today;
        DateOnly day = EndOfWeek(StartOfWeek(today));
        for (int step = 0; step < DAYS_IN_WEEK; step++)
        {
            if (IsWorkingDay(day))
                return day;

            day = day.AddDays(-1);
        }

        return today;
    }

    private int DaysOffBefore(DayOfWeek day)
    {
        int count = 0;
        while (count < DAYS_IN_WEEK - 1 && !_workWeek.Contains((DayOfWeek)(((int)day - count - 1 + DAYS_IN_WEEK) % DAYS_IN_WEEK)))
            count++;

        return count;
    }
}
