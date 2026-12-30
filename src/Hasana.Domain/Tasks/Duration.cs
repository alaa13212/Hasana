using System.Globalization;
using System.Text.RegularExpressions;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.Tasks;

/// <summary>The value of a Duration field, in seconds: how it is written in hours and minutes, and read from what a person types.</summary>
public static partial class Duration
{
    public const int SECONDS_IN_MINUTE = 60;

    public const int SECONDS_IN_HOUR = 3600;

    /// <summary>The longest value, 100,000 hours.</summary>
    public const int MAX_SECONDS = 100_000 * SECONDS_IN_HOUR;

    /// <summary>The most characters a value is typed in.</summary>
    public const int MAX_TEXT_LENGTH = 40;

    /// <summary>Whether <paramref name="seconds" /> are whole minutes, from none to the longest value.</summary>
    public static bool IsValid(int seconds) => seconds is >= 0 and <= MAX_SECONDS && seconds % SECONDS_IN_MINUTE == 0;

    /// <summary>The value nearest to <paramref name="seconds" /> in whole minutes; null below none and past the longest value.</summary>
    public static int? Of(decimal seconds) =>
        seconds is >= 0 and <= MAX_SECONDS ? (int)Math.Round(seconds / SECONDS_IN_MINUTE, MidpointRounding.AwayFromZero) * SECONDS_IN_MINUTE : null;

    /// <summary>The value nearest to <paramref name="minutes" />; null as <see cref="Of" /> gives it.</summary>
    public static int? OfMinutes(decimal minutes) => minutes is >= 0 and <= MAX_SECONDS ? Of(minutes * SECONDS_IN_MINUTE) : null;

    /// <summary>The whole hours and the minutes left of <paramref name="seconds" />, to the nearest minute.</summary>
    public static (long Hours, long Minutes) Split(decimal seconds)
    {
        long minutes = (long)Math.Round(seconds / SECONDS_IN_MINUTE, MidpointRounding.AwayFromZero);
        return Math.DivRem(minutes, SECONDS_IN_HOUR / SECONDS_IN_MINUTE);
    }

    /// <summary>The value <paramref name="seconds" /> in English letters and Western digits, such as "24h 30m".</summary>
    public static string Write(int seconds) => Split(seconds) switch
    {
        (0, long minutes) => $"{minutes.ToInvariantString()}m",
        (long hours, 0) => $"{hours.ToInvariantString()}h",
        (long hours, long minutes) => $"{hours.ToInvariantString()}h {minutes.ToInvariantString()}m",
    };

    /// <summary>The seconds <paramref name="text" /> says in hours, minutes or both, such as "1.5h", "90m" or "1h 30m", in English or Arabic; null when it says no value.</summary>
    public static int? Read(string? text)
    {
        Match match = Typed().Match((text ?? string.Empty).ToWesternNumber());
        if (!match.Success)
            return null;

        decimal seconds = 0;
        foreach ((string part, int unit) in new[] { ("hours", SECONDS_IN_HOUR), ("minutes", SECONDS_IN_MINUTE) })
        {
            if (!match.Groups[part].Success)
                continue;

            if (!decimal.TryParse(match.Groups[part].ValueSpan, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal amount) || amount > MAX_SECONDS)
                return null;

            seconds += amount * unit;
        }

        return Of(seconds);
    }

    [GeneratedRegex(@"^\s*(?=\S)(?:(?<hours>\d+(?:\.\d+)?)\s*(?:h|hrs?|hours?|س|ساعة|ساعات))?\s*(?:(?<minutes>\d+(?:\.\d+)?)\s*(?:m|mins?|minutes?|د|دقيقة|دقائق))?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Typed();
}
