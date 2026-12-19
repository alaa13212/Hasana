using Hasana.Domain.Calendar;

namespace Hasana.Application.Filtering;

/// <summary>The day or period a date condition names.</summary>
public sealed class FilterDate
{
    /// <summary>The most days a condition counts back or ahead.</summary>
    public const int MAX_COUNT = 36_500;

    public RelativeDay Kind { get; set; } = RelativeDay.Today;

    /// <summary>How many days back or ahead, for <see cref="RelativeDay.DaysAgo" /> and <see cref="RelativeDay.DaysAhead" />.</summary>
    public int Count { get; set; }

    /// <summary>The date written out, for <see cref="RelativeDay.On" />.</summary>
    public DateOnly? On { get; set; }

    /// <summary>The first and last day of the period on <paramref name="calendar" />; null while no date is written.</summary>
    public (DateOnly From, DateOnly To)? RangeIn(WorkingCalendar calendar)
    {
        DateOnly today = calendar.Today;
        int count = Math.Clamp(Count, 0, MAX_COUNT);
        return Kind switch
        {
            RelativeDay.On => On is { } day ? (day, day) : null,
            RelativeDay.Today => (today, today),
            RelativeDay.Yesterday => (today.AddDays(-1), today.AddDays(-1)),
            RelativeDay.Tomorrow => (today.AddDays(1), today.AddDays(1)),
            RelativeDay.DaysAgo => (today.AddDays(-count), today.AddDays(-count)),
            RelativeDay.DaysAhead => (today.AddDays(count), today.AddDays(count)),
            RelativeDay.ThisWeek => WeekFrom(calendar.StartOfWeek(today)),
            RelativeDay.LastWeek => WeekFrom(calendar.StartOfWeek(today).AddDays(-WorkingCalendar.DAYS_IN_WEEK)),
            RelativeDay.NextWeek => WeekFrom(calendar.StartOfWeek(today).AddDays(WorkingCalendar.DAYS_IN_WEEK)),
            RelativeDay.ThisMonth => MonthOf(today),
            RelativeDay.LastMonth => MonthOf(today.AddMonths(-1)),
            RelativeDay.NextMonth => MonthOf(today.AddMonths(1)),
            _ => null,
        };
    }

    private static (DateOnly, DateOnly) WeekFrom(DateOnly first) => (first, first.AddDays(WorkingCalendar.DAYS_IN_WEEK - 1));

    private static (DateOnly, DateOnly) MonthOf(DateOnly day)
    {
        DateOnly first = new(day.Year, day.Month, 1);
        return (first, first.AddMonths(1).AddDays(-1));
    }
}
