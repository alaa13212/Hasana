using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>What picking a Goal period needs: today in the organisation's time zone, and the month its goal years start.</summary>
public sealed record GoalCalendar(DateOnly Today, int YearStartMonth)
{
    /// <summary>The goal year today is in.</summary>
    public GoalYear Year => GoalYear.Of(Today, YearStartMonth);
}
