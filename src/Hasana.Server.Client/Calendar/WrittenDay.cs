namespace Hasana.Server.Client.Calendar;

/// <summary>A day of a month as someone wrote it, perhaps without its month or year.</summary>
internal readonly record struct WrittenDay(int Day, int? Month = null, int? Year = null)
{
    private const int MONTHS_IN_YEAR = 12;

    /// <summary>The years after which a 29 February is sure to have come again.</summary>
    private const int LEAP_YEARS_APART = 8;

    /// <summary>How many months ago a day without a year may be and still be of this year.</summary>
    private const int MONTHS_AGO = 6;

    /// <summary>The nearest day it can be, read on <paramref name="today" />: without a month today or the next to come, without a year in this year or, when that is long ago, in the next to have it; null for no day at all.</summary>
    public DateOnly? Near(DateOnly today)
    {
        if (Year is { } year)
            return DayIn(year, Month!.Value);

        DateOnly earliest = Month is null ? today : today.AddMonths(-MONTHS_AGO);
        return Candidates(today, 1).Cast<DateOnly?>().FirstOrDefault(day => day >= earliest);
    }

    /// <summary>The last day it can be that is not after <paramref name="end" />; null for no day at all.</summary>
    public DateOnly? LastBy(DateOnly end) =>
        Year is { } year ? DayIn(year, Month!.Value) : Candidates(end, -1).Cast<DateOnly?>().FirstOrDefault(day => day <= end);

    /// <summary>The days it can be from the month or year of <paramref name="from" /> on, forwards or backwards as <paramref name="step" /> says.</summary>
    private IEnumerable<DateOnly> Candidates(DateOnly from, int step)
    {
        WrittenDay written = this;
        IEnumerable<DateOnly?> days = Month is { } month
            ? Enumerable.Range(0, LEAP_YEARS_APART + 1).Select(count => written.DayIn(from.Year + count * step, month))
            : Enumerable.Range(0, MONTHS_IN_YEAR).Select(count => new DateOnly(from.Year, from.Month, 1).AddMonths(count * step)).Select(first => written.DayIn(first.Year, first.Month));
        return days.OfType<DateOnly>();
    }

    private DateOnly? DayIn(int year, int month) =>
        month is >= 1 and <= MONTHS_IN_YEAR && Day >= 1 && Day <= DateTime.DaysInMonth(year, month) ? new DateOnly(year, month, Day) : null;
}
