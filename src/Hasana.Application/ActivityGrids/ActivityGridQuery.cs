using Hasana.Application.Refusals;

namespace Hasana.Application.ActivityGrids;

/// <summary>Which Activity grid to read, and over which days.</summary>
public sealed class ActivityGridQuery
{
    public ActivityGridSubject Subject { get; set; }

    /// <summary>The calendar year before the current one to show; null for the last 12 months.</summary>
    public int? Year { get; set; }

    /// <summary>The days asked for as of <paramref name="today" />; refuses a year that is not an earlier one with <see cref="Refusal.InvalidActivityGrid" />.</summary>
    public ActivityGridDates DatesOn(DateOnly today)
    {
        if (Year is not { } year)
            return new ActivityGridDates(today.AddYears(-1).AddDays(1), today);

        if (year < DateOnly.MinValue.Year || year >= today.Year)
            throw new RefusedException(Refusal.InvalidActivityGrid);

        return new ActivityGridDates(new DateOnly(year, 1, 1), new DateOnly(year + 1, 1, 1).AddDays(-1));
    }
}
