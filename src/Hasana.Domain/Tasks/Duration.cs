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

    /// <summary>The value nearest to <paramref name="minutes" />, at least one minute for any above none; null as <see cref="Of" /> gives it.</summary>
    public static int? OfMinutes(decimal minutes) => minutes switch
    {
        > 0 and < 1 => SECONDS_IN_MINUTE,
        >= 0 and <= MAX_SECONDS => Of(minutes * SECONDS_IN_MINUTE),
        _ => null,
    };

    /// <summary>The value <paramref name="seconds" /> in English letters and Western digits, such as "24h 30m".</summary>
    public static string Write(int seconds) => Write(seconds, DurationUnits.ENGLISH);

    /// <summary><paramref name="seconds" />, to the nearest minute, in hours and minutes as <paramref name="units" /> write them and Western digits.</summary>
    public static string Write(decimal seconds, DurationUnits units)
    {
        long total = (long)Math.Round(seconds / SECONDS_IN_MINUTE, MidpointRounding.AwayFromZero);
        (long hours, long minutes) = Math.DivRem(total, SECONDS_IN_HOUR / SECONDS_IN_MINUTE);
        string inHours = string.Format(CultureInfo.InvariantCulture, units.Hours, hours);
        string inMinutes = string.Format(CultureInfo.InvariantCulture, units.Minutes, minutes);
        if (hours == 0)
            return inMinutes;

        return minutes == 0 ? inHours : $"{inHours} {inMinutes}";
    }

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

    /// <summary>Reads <paramref name="text" /> as <see cref="Read" /> does, a blank one as no value; false when it is no duration.</summary>
    public static bool TryRead(string? text, out int? seconds)
    {
        seconds = Read(text);
        return seconds is not null || string.IsNullOrWhiteSpace(text);
    }

    [GeneratedRegex(@"^\s*(?=\S)(?:(?<hours>\d+(?:\.\d+)?)\s*(?:h|hrs?|hours?|س|ساعة|ساعات))?\s*(?:(?<minutes>\d+(?:\.\d+)?)\s*(?:m|mins?|minutes?|د|دقيقة|دقائق))?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Typed();
}
