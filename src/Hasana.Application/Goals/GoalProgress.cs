using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>How far a goal is, the same for every reader.</summary>
public sealed record GoalProgress
{
    public required GoalMeasure Measure { get; init; }

    /// <summary>The number of the progress line, which setting a value and changing the measure name.</summary>
    public required int Line { get; init; }

    /// <summary>When the line began.</summary>
    public required DateTimeOffset LineStartedAt { get; init; }

    /// <summary>
    ///     How far the goal is: the value set last on the line or brought by an import, the starting value while there is none, or what an automatic goal is worked out to be now; for a closed goal the
    ///     one it closed at. Null while nothing counts towards an automatic goal, and for a goal without a measure.
    /// </summary>
    public required decimal? Current { get; init; }

    /// <summary>When the goal was at <see cref="Current" />: at its closing, or now.</summary>
    public required DateTimeOffset CurrentAt { get; init; }

    /// <summary>The values on the line, oldest first: those set by hand and the one an import brought, or the one kept each day for an automatic goal.</summary>
    public required IReadOnlyList<GoalValueRow> Values { get; init; }

    /// <summary>The values from before the way of measuring or the unit last changed, newest first.</summary>
    public required IReadOnlyList<GoalValueRow> EarlierValues { get; init; }

    /// <summary>Whether the caller may set values of a goal measured by hand and remove those set, which nobody may once the goal is closed.</summary>
    public required bool CanSetValue { get; init; }

    /// <summary>The progress of <paramref name="goal" /> with what <paramref name="readout" /> holds.</summary>
    public static GoalProgress From(Goal goal, GoalProgressReadout readout)
    {
        ILookup<bool, GoalValue> values = readout.Values.ToLookup(value => value.Line == goal.Line);
        return new GoalProgress
        {
            Measure = goal.Measure,
            Line = goal.Line,
            LineStartedAt = goal.LineStartedAt,
            Current = readout.Standing?.Current,
            CurrentAt = readout.StandingAt,
            Values = values[true].Select(GoalValueRow.From).ToList(),
            EarlierValues = values[false].Reverse().Select(GoalValueRow.From).ToList(),
            CanSetValue = readout.CanSetValue,
        };
    }
}

/// <summary>What a goal's progress adds to the goal: every value ever set or kept for it, oldest first, with their people, how far it is, null for nowhere, and when, and whether the caller may set one.</summary>
public readonly record struct GoalProgressReadout(IReadOnlyList<GoalValue> Values, GoalStanding? Standing, DateTimeOffset StandingAt, bool CanSetValue);
