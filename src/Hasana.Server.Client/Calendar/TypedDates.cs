using System.Globalization;
using Hasana.Domain.Calendar;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Calendar;

/// <summary>Reads dates typed in English or Arabic, the day before the month, as counted in the organisation's calendar.</summary>
public sealed class TypedDates(WorkingCalendar calendar)
{
    private const char SPACE = ' ';
    private const char SLASH = '/';
    private const char DASH = '-';
    private const char PLUS = '+';

    /// <summary>How many parts a date with its year is written in.</summary>
    private const int WHOLE_DATE_PARTS = 3;

    private const int YEAR_LENGTH = 4;
    private const int SHORT_YEAR_LENGTH = 2;
    private const int CENTURY = 2000;
    private const int FIRST_YEAR = 1900;
    private const int LAST_YEAR = 2199;
    private const int MAX_DAYS_AHEAD = 9999;

    /// <summary>How many months before the end of a range a start without a year still belongs to it.</summary>
    private const int MONTHS_IN_RANGE = 6;

    /// <summary>The day, or the range from one day to a later one, that <paramref name="text" /> says; null when it is not understood.</summary>
    public DateRange? Read(string text)
    {
        string folded = DateWords.Fold(text);
        if (ReadFolded(folded) is { } day)
            return new DateRange(null, day);

        foreach (string mark in DateWords.RangeMarks)
        {
            for (int at = folded.IndexOf(mark, StringComparison.Ordinal); at >= 0; at = folded.IndexOf(mark, at + 1, StringComparison.Ordinal))
            {
                if (ReadFolded(folded[(at + mark.Length)..].Trim()) is { } end && ReadStartFolded(folded[..at].Trim(), end) is { } start && start <= end)
                    return new DateRange(start, end);
            }
        }

        return null;
    }

    /// <summary>The day the last words of <paramref name="text" /> name, such as "tomorrow", "next Friday" or "5 Jan", after other words; null for none, and for one written in digits alone.</summary>
    public TypedDay? ReadLast(string text)
    {
        string[] words = text.Split(SPACE, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (int count = Math.Min(WHOLE_DATE_PARTS, words.Length); count > 0; count--)
        {
            string[] last = words[^count..];
            if (!last.Any(word => word.Any(char.IsLetter)) || ReadFolded(DateWords.Fold(string.Join(SPACE, last))) is not { } day)
                continue;

            int start = words.Length - count;
            while (start > 0 && DateWords.LeadingWords.Contains(DateWords.Fold(words[start - 1])))
                start--;

            return start == 0 ? null : new TypedDay(day, string.Join(SPACE, words[start..]), string.Join(SPACE, words[..start]));
        }

        return null;
    }

    /// <summary>The first day of a range that ends on <paramref name="end" />, near it where <paramref name="text" /> leaves that open; null when it is not understood.</summary>
    public DateOnly? ReadStart(string text, DateOnly? end)
    {
        string folded = DateWords.Fold(text);
        return end is { } known ? ReadStartFolded(folded, known) : ReadFolded(folded);
    }

    private DateOnly? ReadStartFolded(string folded, DateOnly end)
    {
        if (DateWords.WeekdayOf(folded) is { } weekday)
            return Next(weekday) is var next && (next <= end || DateWords.IsThis(folded)) ? next : weekday.FirstDayOfWeekOf(end);

        if (WrittenDayOf(folded) is not { } written)
            return ReadFolded(folded);

        DateOnly? last = written.LastBy(end);
        return written.Month is null || last >= end.AddMonths(-MONTHS_IN_RANGE) ? last : written.Near(calendar.Today);
    }

    private DateOnly? ReadFolded(string folded)
    {
        if (DateWords.NamedDayOf(folded) is { } named)
            return DayOf(named);

        if (DateWords.WeekdayOf(folded) is { } weekday)
            return Next(weekday);

        if (DateWords.NextWeekdayOf(folded) is { } later)
            return InNextWeek(later);

        if (folded.StartsWith(PLUS))
            return NumberOf(folded[1..].Trim()) is { } days and <= MAX_DAYS_AHEAD ? calendar.Today.AddDays(days) : null;

        return WrittenDayOf(folded)?.Near(calendar.Today);
    }

    private DateOnly DayOf(NamedDay named) => named switch
    {
        NamedDay.Today => calendar.Today,
        NamedDay.Tomorrow => calendar.Today.AddDays(1),
        NamedDay.NextWeek => calendar.FirstWorkingDayOfNextWeek(),
        _ => throw new ArgumentOutOfRangeException(nameof(named), named, null),
    };

    /// <summary>The first <paramref name="weekday" /> after today.</summary>
    private DateOnly Next(DayOfWeek weekday) => weekday.FirstDayOfWeekOf(calendar.Today).AddDays(WorkingCalendar.DAYS_IN_WEEK);

    /// <summary>The <paramref name="weekday" /> of the organisation's week after the current one.</summary>
    private DateOnly InNextWeek(DayOfWeek weekday) => weekday.FirstDayOfWeekOf(WorkingCalendar.EndOfWeek(calendar.StartOfWeek(calendar.Today)).AddDays(WorkingCalendar.DAYS_IN_WEEK));

    private static WrittenDay? WrittenDayOf(string folded)
    {
        string[] slashed = folded.Split(SLASH, StringSplitOptions.TrimEntries);
        if (slashed.Length > 1)
            return slashed.Length <= WHOLE_DATE_PARTS && NumberOf(slashed[1]) is { } month ? WrittenDayOf(new DateParts(slashed[0], month, slashed.ElementAtOrDefault(2))) : null;

        string[] dashed = folded.Split(DASH, StringSplitOptions.TrimEntries);
        if (dashed.Length == WHOLE_DATE_PARTS && NumberOf(dashed[1]) is { } dashedMonth)
            return dashed[0].Length == YEAR_LENGTH ? WrittenDayOf(new DateParts(dashed[2], dashedMonth, dashed[0])) : WrittenDayOf(new DateParts(dashed[0], dashedMonth, dashed[2]));

        return folded.Split(SPACE) switch
        {
            [{ } day] => NumberOf(day) is { } number ? new WrittenDay(number) : null,
            [{ } first, { } second, .. { } year] when year.Length <= 1 =>
                DateWords.MonthOf(second) is { } named ? WrittenDayOf(new DateParts(first, named, year.FirstOrDefault()))
                : DateWords.MonthOf(first) is { } leading ? WrittenDayOf(new DateParts(second, leading, year.FirstOrDefault()))
                : null,
            _ => null,
        };
    }

    private static WrittenDay? WrittenDayOf(DateParts parts)
    {
        if (NumberOf(parts.Day) is not { } number)
            return null;

        if (parts.Year is null)
            return new WrittenDay(number, parts.Month);

        return YearOf(parts.Year) is { } year ? new WrittenDay(number, parts.Month, year) : null;
    }

    private static int? YearOf(string text) => (NumberOf(text), text.Length) switch
    {
        ({ } year and >= FIRST_YEAR and <= LAST_YEAR, YEAR_LENGTH) => year,
        ({ } year, SHORT_YEAR_LENGTH) => CENTURY + year,
        _ => null,
    };

    private static int? NumberOf(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : null;

    /// <summary>The parts of a date as typed, its month already read.</summary>
    private readonly record struct DateParts(string Day, int Month, string? Year);
}
