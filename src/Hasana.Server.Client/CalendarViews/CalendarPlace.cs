using Hasana.Domain.Calendar;
using Hasana.Domain.Views;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.CalendarViews;

/// <summary>Where a Calendar view stands: the month or week it shows and the day chosen in it.</summary>
public readonly record struct CalendarPlace
{
    private static readonly DateOnly EARLIEST = DateOnly.MinValue.AddMonths(2);
    private static readonly DateOnly LATEST = DateOnly.MaxValue.AddMonths(-2);

    /// <summary>What the view shows at a time.</summary>
    public CalendarSpan Span { get; }

    /// <summary>The day chosen, which the month or week shown holds.</summary>
    public DateOnly Day { get; }

    /// <summary>The place that shows <paramref name="day" />, or the nearest one a calendar can lay out.</summary>
    public CalendarPlace(CalendarSpan span, DateOnly day)
    {
        Span = span;
        Day = day < EARLIEST ? EARLIEST : day > LATEST ? LATEST : day;
    }

    /// <summary>The place <paramref name="count" /> months or weeks later, or earlier when negative; a month opens on <paramref name="today" /> when it holds it, else on its first day.</summary>
    public CalendarPlace Turn(int count, DateOnly today)
    {
        if (Span == CalendarSpan.Week)
            return new CalendarPlace(Span, Day.AddDays(count * WorkingCalendar.DAYS_IN_WEEK));

        DateOnly first = new DateOnly(Day.Year, Day.Month, 1).AddMonths(count);
        return new CalendarPlace(Span, IsSameMonth(first, today) ? today : first);
    }

    /// <summary>Whether <paramref name="day" /> is in the month shown, or anywhere at all in a week.</summary>
    public bool IsOwnDay(DateOnly day) => Span == CalendarSpan.Week || IsSameMonth(Day, day);

    /// <summary>The first day of each week shown, in the weeks of <paramref name="calendar" />.</summary>
    public IEnumerable<DateOnly> WeeksIn(WorkingCalendar calendar)
    {
        DateOnly week = calendar.StartOfWeek(Day);
        if (Span == CalendarSpan.Week)
            return [week];

        DateOnly next = new DateOnly(Day.Year, Day.Month, 1).AddMonths(1);
        return week.DayOfWeek.WeeksOfMonth(Day).Select(days => days[0]).Where(first => first < next);
    }

    /// <summary>The first and last days shown, in the weeks of <paramref name="calendar" />.</summary>
    public (DateOnly First, DateOnly Last) DaysIn(WorkingCalendar calendar)
    {
        List<DateOnly> weeks = WeeksIn(calendar).ToList();
        return (weeks[0], WorkingCalendar.EndOfWeek(weeks[^1]));
    }

    private static bool IsSameMonth(DateOnly day, DateOnly other) => (day.Year, day.Month) == (other.Year, other.Month);
}
