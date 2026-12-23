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

    /// <summary><paramref name="range" /> as read on <paramref name="today" />, each year left out when it is the current one; with every year while today is null.</summary>
    public static WrittenRange From(DateRange range, DateOnly? today)
    {
        if (range is not { Start: { } start, End: { } end } || start == end)
            return new WrittenRange(null, (range.End ?? range.Start) is { } day ? Write(day) : string.Empty);

        bool isWithinAMonth = start.Year == end.Year && start.Month == end.Month;
        return new WrittenRange(isWithinAMonth ? start.Day.ToString(CultureInfo.CurrentCulture) : Write(start), Write(end));

        string Write(DateOnly date) => today is { } known ? date.ToDayAndMonth(known) : date.ToShortDate();
    }
}
