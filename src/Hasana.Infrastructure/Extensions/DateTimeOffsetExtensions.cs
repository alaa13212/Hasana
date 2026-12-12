namespace Hasana.Infrastructure.Extensions;

internal static class DateTimeOffsetExtensions
{
    /// <summary>The moment <paramref name="days" /> days before <paramref name="moment" />, no earlier than the calendar's first moment.</summary>
    public static DateTimeOffset DaysBefore(this DateTimeOffset moment, int days) =>
        moment.AddDays(-Math.Min(days, (moment - DateTimeOffset.MinValue).Days));
}
