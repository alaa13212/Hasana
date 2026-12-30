using System.Globalization;

namespace Hasana.Server.Client.Extensions;

/// <summary>Reads moments that addresses give in seconds since 1970.</summary>
public static class UnixSecondsExtensions
{
    /// <summary>The moment <paramref name="seconds" /> names; null when it names none.</summary>
    public static DateTimeOffset? ParseUnixSeconds(this string? seconds) =>
        long.TryParse(seconds, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long since) && since >= DateTimeOffset.MinValue.ToUnixTimeSeconds() && since <= DateTimeOffset.MaxValue.ToUnixTimeSeconds()
            ? DateTimeOffset.FromUnixTimeSeconds(since)
            : null;
}
