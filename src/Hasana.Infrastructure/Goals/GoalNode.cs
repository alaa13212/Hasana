using Hasana.Domain.Extensions;
using Hasana.Domain.Goals;

namespace Hasana.Infrastructure.Goals;

/// <summary>What the progress of a goal, and of the goals above it, takes from the goal itself.</summary>
internal sealed class GoalNode
{
    public required long Id { get; init; }

    public required GoalMeasure Measure { get; init; }

    /// <summary>The number of the goal's progress line.</summary>
    public required int Line { get; init; }

    /// <summary>Whether the goal is closed.</summary>
    public required bool IsClosed { get; init; }

    /// <summary>What the goal closed as; null while it is open.</summary>
    public required GoalStatus? Result { get; init; }

    /// <summary>How far the goal was when it closed; null for an open one and for one that was nowhere.</summary>
    public required GoalStanding? ClosedAt { get; init; }

    /// <summary>The value on the goal's line set last; null for none.</summary>
    public required decimal? LatestValue { get; init; }

    /// <summary>Whether the goal's progress moves with its sub-goals.</summary>
    public bool IsCountingSubgoals => !IsClosed && GoalMeasureKindExtensions.FROM_SUBGOALS.Contains(Measure.Kind);

    /// <summary>The number the open goal is at, <paramref name="contributions" /> being what its connected items give it; null for nowhere.</summary>
    public decimal? CurrentOf(IEnumerable<(GoalContribution, int)> contributions)
    {
        if (Measure.Kind.IsAutomatic())
            return Measure.CurrentOf(contributions);

        return Measure.IsMeasured ? LatestValue ?? Measure.Start : null;
    }
}
