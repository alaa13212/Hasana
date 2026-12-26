using Hasana.Application.Goals;
using Hasana.Domain.Goals;

// ReSharper disable UnusedAutoPropertyAccessor.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>How far a goal is as an agent reads it.</summary>
public sealed record AgentGoalProgress
{
    /// <summary>The most values shown.</summary>
    private const int MAX_VALUES = 50;

    public required GoalMeasure Measure { get; init; }

    /// <summary>What the goal is at, in <see cref="Measure" />; null for nowhere.</summary>
    public required decimal? Current { get; init; }

    /// <summary>When the goal was at <see cref="Current" />: at its closing, or now.</summary>
    public required DateTimeOffset CurrentAt { get; init; }

    /// <summary>When the goal began to be measured this way.</summary>
    public required DateTimeOffset LineStartedAt { get; init; }

    /// <summary>The newest values of the goal, those from before its way of measuring or unit last changed after the others.</summary>
    public required IReadOnlyList<GoalValueRow> LatestValues { get; init; }

    /// <summary>How many values the goal has, those left out too.</summary>
    public required int ValueCount { get; init; }

    /// <summary>What <paramref name="progress" /> says.</summary>
    public static AgentGoalProgress From(GoalProgress progress) => new()
    {
        Measure = progress.Measure,
        Current = progress.Current,
        CurrentAt = progress.CurrentAt,
        LineStartedAt = progress.LineStartedAt,
        LatestValues = progress.Values.Reverse().Concat(progress.EarlierValues).Take(MAX_VALUES).ToList(),
        ValueCount = progress.Values.Count + progress.EarlierValues.Count,
    };
}
