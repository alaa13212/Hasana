using System.Globalization;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Extensions;

/// <summary>The two ends of a range in words, such as "20" and "29 Dec", the month written once when both days share it.</summary>
/// <param name="First">The first day; null for a single date.</param>
/// <param name="Last">The last day, or the single date; empty for none.</param>
public readonly record struct WrittenRange(string? First, string Last)
{
    /// <summary>What stands between the two ends.</summary>
    public const string MARK = " – ";

    /// <summary>Both ends in one text.</summary>
    public string Text => First is null ? Last : First + MARK + Last;

    /// <summary>
    ///     <paramref name="range" /> as read on <paramref name="today" />, without years while both ends are near it and with the year once when they share it; with every
    ///     year while today is null.
    /// </summary>
    public static WrittenRange From(DateRange range, DateOnly? today)
    {
        if (range is not { Start: { } start, End: { } end } || start == end)
            return new WrittenRange(null, (range.End ?? range.Start) is { } day ? Write(day) : string.Empty);

        bool hasYear = today is not { } known || start.NeedsYear(known) || end.NeedsYear(known);
        string last = hasYear ? end.ToWholeDate() : end.ToDayAndMonth();
        if (start.Year != end.Year)
            return new WrittenRange(hasYear ? start.ToWholeDate() : start.ToDayAndMonth(), last);

        return new WrittenRange(start.Month == end.Month ? start.Day.ToString(CultureInfo.CurrentCulture) : start.ToDayAndMonth(), last);

        string Write(DateOnly date) => today is { } now ? date.ToDayAndMonth(now) : date.ToWholeDate();
    }
}
