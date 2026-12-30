using System.Globalization;

namespace Hasana.Domain.Extensions;

public static class TimeOnlyExtensions
{
    private const string TIME_OF_DAY_FORMAT = "HH:mm";

    /// <summary>The hour and minute of <paramref name="time" />, such as "08:30", in every language.</summary>
    public static string ToTimeOfDay(this TimeOnly time) => time.ToString(TIME_OF_DAY_FORMAT, CultureInfo.InvariantCulture);
}
