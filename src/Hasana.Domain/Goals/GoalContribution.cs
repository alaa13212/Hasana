using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;

namespace Hasana.Domain.Goals;

/// <summary>What one connected item gives to the progress of a goal.</summary>
/// <param name="Amount">For a counted item, its percentage between 0 and 100 in an average, or its value in a sum; 0 for any other.</param>
public readonly record struct GoalContribution(GoalItemCounting Counting, decimal Amount)
{
    /// <summary>What <paramref name="subgoal" /> gives to a goal measured by <paramref name="measure" />.</summary>
    public static GoalContribution Of(GoalMeasure measure, SubgoalStanding subgoal)
    {
        if (!GoalMeasureKindExtensions.FROM_SUBGOALS.Contains(measure.Kind))
            return None(GoalItemCounting.Related);

        if (subgoal.Result == GoalStatus.Dropped)
            return None(GoalItemCounting.Dropped);

        if (!subgoal.Measure.IsMeasured)
            return None(GoalItemCounting.NoMeasure);

        bool isSum = measure.Kind == GoalMeasureKind.SubgoalSum;
        if (isSum && !subgoal.Measure.IsInUnitOf(measure))
            return None(GoalItemCounting.AnotherUnit);

        if (subgoal.Current is not { } current)
            return None(GoalItemCounting.NoProgress);

        return new GoalContribution(GoalItemCounting.Counted, isSum ? current : Math.Clamp(subgoal.Measure.ShareAt(current), 0, GoalMeasure.WHOLE));
    }

    /// <summary>What <paramref name="project" />, null for one that is no Delivery project, gives to a goal measured by <paramref name="measure" />.</summary>
    public static GoalContribution Of(GoalMeasure measure, ProjectMilestoneStanding? project)
    {
        if (measure.Kind != GoalMeasureKind.Milestones || project is not { } standing)
            return None(GoalItemCounting.Related);

        if (standing.LastReported == StatusUpdateValue.Dropped)
            return None(GoalItemCounting.Dropped);

        return standing.Count == 0
            ? None(GoalItemCounting.NoMilestones)
            : new GoalContribution(GoalItemCounting.Counted, (decimal)standing.ReachedCount * GoalMeasure.WHOLE / standing.Count);
    }

    /// <summary>An item kept out for the reason <paramref name="counting" /> gives.</summary>
    public static GoalContribution None(GoalItemCounting counting) => new(counting, 0);
}
