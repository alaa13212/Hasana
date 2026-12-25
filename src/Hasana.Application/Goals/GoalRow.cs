using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>A goal as the page of a project or portfolio connected to it shows it.</summary>
/// <param name="Standing">How far the goal is, whatever of it counts; null while it is nowhere.</param>
public sealed record GoalRow(GoalSummary Goal, GoalStanding? Standing)
{
    /// <summary>The row of <paramref name="goal" />, which is as far as <paramref name="standing" /> says.</summary>
    public static GoalRow From(GoalSummary goal, GoalStanding? standing) => new(goal, standing);
}
