using Hasana.Application.Refusals;

namespace Hasana.Application.ActivityGrids;

/// <summary>Which day of which Activity grid to list.</summary>
public sealed class ActivityGridDayQuery
{
    public ActivityGridSubject Subject { get; set; }

    public DateOnly Day { get; set; }

    /// <summary>Whether to list everything of the day, not only the latest.</summary>
    public bool IsWhole { get; set; }

    /// <summary>The day asked for; refuses one after <paramref name="today" /> with <see cref="Refusal.InvalidActivityGrid" />.</summary>
    public ActivityGridDates DatesOn(DateOnly today) => Day <= today ? new ActivityGridDates(Day, Day) : throw new RefusedException(Refusal.InvalidActivityGrid);
}
