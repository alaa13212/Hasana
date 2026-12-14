using System.Globalization;

namespace Hasana.Domain.Extensions;

public static class DateOnlyExtensions
{
    private const string ISO_DATE_FORMAT = "yyyy-MM-dd";

    /// <summary>The ISO-8601 date string of <paramref name="date" />, or null.</summary>
    public static string? ToIsoDate(this DateOnly? date) =>
        date?.ToString(ISO_DATE_FORMAT, CultureInfo.InvariantCulture);

    /// <summary>Parses an ISO-8601 date string written by <see cref="ToIsoDate" />.</summary>
    public static DateOnly ParseIsoDate(this string value) =>
        DateOnly.ParseExact(value, ISO_DATE_FORMAT, CultureInfo.InvariantCulture);
}
