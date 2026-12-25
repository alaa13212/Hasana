using Hasana.Domain.Goals;

namespace Hasana.Domain.Extensions;

public static class GoalMeasureKindExtensions
{
    /// <summary>The ways that count what is connected to the goal.</summary>
    public static readonly IReadOnlyList<GoalMeasureKind> AUTOMATIC = Enum.GetValues<GoalMeasureKind>().Where(IsAutomatic).ToArray();

    /// <summary>The ways that count sub-goals.</summary>
    public static readonly IReadOnlyList<GoalMeasureKind> FROM_SUBGOALS = [GoalMeasureKind.SubgoalAverage, GoalMeasureKind.SubgoalSum];

    /// <summary>Whether someone sets the goal's values.</summary>
    public static bool IsByHand(this GoalMeasureKind kind) => kind is GoalMeasureKind.Percentage or GoalMeasureKind.Number;

    /// <summary>Whether the goal's progress is worked out from what is connected to it.</summary>
    public static bool IsAutomatic(this GoalMeasureKind kind) => kind is GoalMeasureKind.SubgoalAverage or GoalMeasureKind.SubgoalSum or GoalMeasureKind.Milestones;

    /// <summary>Whether the goal's progress is an average, from 0 to 100%.</summary>
    public static bool IsAverage(this GoalMeasureKind kind) => kind is GoalMeasureKind.SubgoalAverage or GoalMeasureKind.Milestones;

    /// <summary>Whether the goal counts a typed unit.</summary>
    public static bool HasUnit(this GoalMeasureKind kind) => kind is GoalMeasureKind.Number or GoalMeasureKind.SubgoalSum;

    /// <summary>Whether someone sets the starting value and the target.</summary>
    public static bool HasEnds(this GoalMeasureKind kind) => kind.IsByHand() || kind.HasUnit();
}
