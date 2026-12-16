using Hasana.Domain.Reviews;

namespace Hasana.Domain.Calendar;

/// <summary>Working days in the organisation's work week and time zone.</summary>
public sealed class WorkingCalendar
{
    private readonly TimeProvider _clock;
    private readonly HashSet<DayOfWeek> _workWeek;
    private readonly TimeZoneInfo _timeZone;

    /// <summary>The moment it is now, in UTC.</summary>
    public DateTimeOffset Now => _clock.GetUtcNow();

    /// <summary>The date it is now in the organisation's time zone.</summary>
    public DateOnly Today => DayOf(_clock.GetUtcNow());

    public WorkingCalendar(CalendarSettings settings, TimeProvider clock)
    {
        if (settings.WorkWeek.Count == 0)
            throw new ArgumentException("A work week needs at least one day.", nameof(settings));

        _clock = clock;
        _workWeek = settings.WorkWeek.ToHashSet();
        _timeZone = TimeZoneInfo.FindSystemTimeZoneById(settings.TimeZone);
    }

    /// <summary>Whether <paramref name="day" /> is a day of the work week; holidays and personal leave still count.</summary>
    public bool IsWorkingDay(DateOnly day) => _workWeek.Contains(day.DayOfWeek);

    /// <summary>The date <paramref name="moment" /> falls on in the organisation's time zone.</summary>
    public DateOnly DayOf(DateTimeOffset moment) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, _timeZone).DateTime);

    /// <summary>The moment <paramref name="day" /> begins in the organisation's time zone, in UTC, no earlier than the calendar's first moment.</summary>
    public DateTimeOffset StartOf(DateOnly day)
    {
        DateTime midnight = day.ToDateTime(TimeOnly.MinValue);
        TimeSpan offset = _timeZone.GetUtcOffset(midnight);
        return midnight - DateTime.MinValue < offset ? DateTimeOffset.MinValue : new DateTimeOffset(midnight, offset).ToUniversalTime();
    }

    /// <summary>The date <paramref name="workingDays" /> working days from today.</summary>
    public ReviewDue DueIn(int workingDays) => new(AddWorkingDays(Today, workingDays), workingDays);

    /// <summary><paramref name="date" />, allowing the working days since <paramref name="from" />.</summary>
    public ReviewDue DueOn(DateTimeOffset from, DateOnly date) => new(date, WorkingDaysBetween(DayOf(from), date));

    /// <summary>The last working day before <paramref name="day" />.</summary>
    public DateOnly WorkingDayBefore(DateOnly day)
    {
        DateOnly before = day.AddDays(-1);
        while (!IsWorkingDay(before))
            before = before.AddDays(-1);

        return before;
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
    ///     The working days after <paramref name="start" /> up to and including <paramref name="end" />; none when
    ///     <paramref name="end" /> is not after <paramref name="start" />.
    /// </summary>
    public int WorkingDaysBetween(DateOnly start, DateOnly end)
    {
        int count = 0;
        for (DateOnly day = start.AddDays(1); day <= end; day = day.AddDays(1))
        {
            if (IsWorkingDay(day))
                count++;
        }

        return count;
    }

    /// <summary>Whether <paramref name="due" /> has ended in the organisation's time zone.</summary>
    public bool IsLate(DateOnly due) => Today > due;

    /// <summary>The last working day of the current week in the organisation's time zone.</summary>
    public DateOnly LastWorkingDayOfWeek()
    {
        DateOnly today = Today;
        int daysToWeekEnd = _workWeek.Contains(DayOfWeek.Sunday)
            ? 6 - (int)today.DayOfWeek
            : (7 - (int)today.DayOfWeek) % 7;
        DateOnly day = today.AddDays(daysToWeekEnd);
        for (int step = 0; step < 7; step++)
        {
            if (IsWorkingDay(day))
                return day;

            day = day.AddDays(-1);
        }

        return today;
    }
}
