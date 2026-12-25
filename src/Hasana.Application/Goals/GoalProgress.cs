using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>How far a goal is, the same for every reader.</summary>
public sealed record GoalProgress
{
    public required GoalMeasure Measure { get; init; }

    /// <summary>The number of the progress line, which setting a value and changing the measure name.</summary>
    public required int Line { get; init; }

    /// <summary>When the line began, at the starting value.</summary>
    public required DateTimeOffset LineStartedAt { get; init; }

    /// <summary>The value set last on the line, or for a closed goal the one it closed at; the starting value while none is.</summary>
    public required decimal Current { get; init; }

    /// <summary>The values on the line, oldest first.</summary>
    public required IReadOnlyList<GoalValueRow> Values { get; init; }

    /// <summary>The values set before the way of measuring or the unit last changed, newest first.</summary>
    public required IReadOnlyList<GoalValueRow> EarlierValues { get; init; }

    /// <summary>Whether the caller may set and remove values, which nobody may once the goal is closed.</summary>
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
            Current = readout.Standing?.Current ?? goal.Measure.Start,
            Values = values[true].Select(GoalValueRow.From).ToList(),
            EarlierValues = values[false].Reverse().Select(GoalValueRow.From).ToList(),
            CanSetValue = readout.CanSetValue,
        };
    }
}

/// <summary>What a goal's progress adds to the goal: every value ever set for it, oldest first, with their people, how far it is, null without a measure, and whether the caller may set one.</summary>
public readonly record struct GoalProgressReadout(IReadOnlyList<GoalValue> Values, GoalStanding? Standing, bool CanSetValue);
