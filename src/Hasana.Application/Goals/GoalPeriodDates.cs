using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>The first and the last day of a Goal period, which a list of goals can be narrowed to.</summary>
public sealed record GoalPeriodDates(DateOnly StartsOn, DateOnly EndsOn)
{
    public static GoalPeriodDates From(GoalPeriod period) => new(period.StartsOn, period.EndsOn);
}
