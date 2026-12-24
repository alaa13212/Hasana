namespace Hasana.Application.Extensions;

public static class HoursExtensions
{
    /// <summary>The time <paramref name="hours" /> make; null for none.</summary>
    public static TimeSpan? HoursToTime(this double? hours) => hours is { } known ? TimeSpan.FromHours(known) : null;
}
