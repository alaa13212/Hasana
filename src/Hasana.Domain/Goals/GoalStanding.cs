namespace Hasana.Domain.Goals;

/// <summary>How far a goal is at one moment.</summary>
/// <param name="Measure">How the goal is measured then.</param>
/// <param name="Current">The number it is at, in <paramref name="Measure" />.</param>
public sealed record GoalStanding(GoalMeasure Measure, decimal Current)
{
    /// <summary>For the database, which fills the properties afterwards.</summary>
    // ReSharper disable once UnusedMember.Local -- Entity Framework calls it.
    private GoalStanding() : this(GoalMeasure.NONE, 0)
    {
    }
}
