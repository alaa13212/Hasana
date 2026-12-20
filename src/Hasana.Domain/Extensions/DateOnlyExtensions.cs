using System.Globalization;

namespace Hasana.Domain.Extensions;

public static class DateOnlyExtensions
{
    private const string ISO_DATE_FORMAT = "yyyy-MM-dd";

    /// <summary>The ISO-8601 date string of <paramref name="date" />, or null.</summary>
    public static string? ToIsoDate(this DateOnly? date) =>
        date?.ToString(ISO_DATE_FORMAT, CultureInfo.InvariantCulture);

    /// <summary>The ISO-8601 date string of <paramref name="date" />.</summary>
    public static string ToIsoDate(this DateOnly date) =>
        date.ToString(ISO_DATE_FORMAT, CultureInfo.InvariantCulture);

    /// <summary>Parses an ISO-8601 date string; false when <paramref name="value" /> is not one.</summary>
    public static bool TryParseIsoDate(this string? value, out DateOnly date) =>
        DateOnly.TryParseExact(value, ISO_DATE_FORMAT, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    /// <summary>Parses an ISO-8601 date string written by <see cref="ToIsoDate(DateOnly?)" />.</summary>
    public static DateOnly ParseIsoDate(this string value) =>
        DateOnly.ParseExact(value, ISO_DATE_FORMAT, CultureInfo.InvariantCulture);
}
