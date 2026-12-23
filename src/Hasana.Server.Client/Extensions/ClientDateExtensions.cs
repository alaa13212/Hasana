using System.Globalization;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Extensions;

public static class ClientDateExtensions
{
    private const string DAY_AND_MONTH_FORMAT = "d MMM";
    private const string DAY_MONTH_AND_YEAR_FORMAT = "d MMM yyyy";

    /// <summary><paramref name="date" /> whole, such as "24 Dec 2026", for a reader whose today is not known.</summary>
    public static string ToShortDate(this DateOnly date) => date.ToString(DAY_MONTH_AND_YEAR_FORMAT, CultureInfo.CurrentCulture);

    /// <summary>The day and month of <paramref name="date" />, such as "24 Dec", with its year when that is not the year of <paramref name="today" />.</summary>
    public static string ToDayAndMonth(this DateOnly date, DateOnly today) =>
        date.Year == today.Year ? date.ToString(DAY_AND_MONTH_FORMAT, CultureInfo.CurrentCulture) : date.ToShortDate();

    /// <summary>The days of <paramref name="range" /> in one text, as <see cref="WrittenRange" /> puts them; empty for none.</summary>
    public static string ToShortDates(this DateRange range, DateOnly? today = null) => WrittenRange.From(range, today).Text;
}
