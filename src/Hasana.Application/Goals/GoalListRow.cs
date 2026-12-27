using Hasana.Domain.Extensions;
using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>A goal of a list of goals; <c>Standing</c> is null while the goal is nowhere.</summary>
/// <param name="SubgoalCount">How many goals under it the caller may read.</param>
/// <param name="ListedSubgoalCount">How many of those the list shows once the goal is folded open.</param>
public sealed record GoalListRow(GoalSummary Goal, GoalStanding? Standing, int SubgoalCount, int ListedSubgoalCount)
{
    /// <summary>Whether the caller may change the goal.</summary>
    public bool CanEdit { get; init; }

    /// <summary>The number of the progress line a new value of the goal goes on.</summary>
    public int Line { get; init; }

    /// <summary>Whether the caller may set how far the goal is.</summary>
    public bool CanSetValue => CanEdit && !Goal.IsClosed && Standing is { } standing && standing.Measure.Kind.IsByHand();

    /// <summary>The row of <paramref name="goal" /> with what <paramref name="readout" /> holds.</summary>
    public static GoalListRow From(GoalSummary goal, GoalListRowReadout readout) => new(goal, readout.Standing, readout.SubgoalCount, readout.ListedSubgoalCount) { CanEdit = readout.CanEdit, Line = readout.Line };

    /// <summary>The row once <paramref name="edit" /> is made, itself when that is of another goal.</summary>
    public GoalListRow With(GoalEditBase edit) => edit switch
    {
        _ when edit.GoalId != Goal.Id => this,
        GoalEditBase.ToValue set => this with { Standing = Standing is null ? null : Standing with { Current = set.Number } },
        _ => this with { Goal = Goal.With(edit) },
    };
}

/// <summary>What the row of a goal adds to the goal in short: how far it is, and how many goals under it the caller may read and the list shows, whether the caller may change it and the number of its progress line.</summary>
public readonly record struct GoalListRowReadout(GoalStanding? Standing, int SubgoalCount, int ListedSubgoalCount, bool CanEdit, int Line);
