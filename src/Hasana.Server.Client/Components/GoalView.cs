using Hasana.Application.Goals;
using Hasana.Domain.Goals;

namespace Hasana.Server.Client.Components;

/// <summary>All that a goal's page shows, read together.</summary>
public sealed record GoalView(GoalDetail Goal, GoalConnections Connections, GoalProgress Progress, GoalStatusUpdateList Updates)
{
    /// <summary>The page of <paramref name="goal" /> with what <paramref name="readout" /> read beside it.</summary>
    public static GoalView From(GoalDetail goal, GoalViewReadout readout) => new(goal, readout.Connections, readout.Progress, readout.Updates);

    /// <summary>The page once <paramref name="edit" /> is made to its goal.</summary>
    public GoalView With(GoalEditBase edit) => this with { Goal = Goal.With(edit) };

    /// <summary>The page once <paramref name="goal" /> is what it says of its goal.</summary>
    public GoalView With(GoalDetail goal) => this with { Goal = goal };

    /// <summary>The page once the goal is closed with <paramref name="result" />, or reopened for null.</summary>
    public GoalView Closed(GoalStatus? result) => this with { Goal = Goal.Closed(result), Progress = Progress with { CanSetValue = Progress.CanSetValue && result is null } };

    /// <summary>The page once the goal is at <paramref name="number" />.</summary>
    public GoalView At(decimal number) => this with { Progress = Progress with { Current = number } };

    /// <summary>The page once <paramref name="choice" />, of the kind <paramref name="kind" /> says, is connected to the goal.</summary>
    public GoalView Connected(GoalItemKind kind, GoalItemChoice choice) => kind == GoalItemKind.Goal
        ? WithSubgoal(GoalSummary.From(choice, Goal.Period))
        : WithWork(rows => rows.Append(Progress.Measure.Kind == GoalMeasureKind.Milestones && choice.IsDelivery ? ConnectedWorkRow.From(choice, kind).Counted() : ConnectedWorkRow.From(choice, kind)));

    /// <summary>The page once <paramref name="subgoal" /> is made or connected under the goal.</summary>
    public GoalView WithSubgoal(GoalSummary subgoal) => WithSubgoals(rows => rows.Append(ConnectedGoalRow.From(subgoal)));

    /// <summary>The page once <paramref name="item" /> is no longer connected to the goal.</summary>
    public GoalView Disconnected(GoalItem item) => WithSubgoals(rows => rows.Where(row => row.Goal.Id != item.SubgoalId)).WithWork(rows => rows.Where(row => row.Item != item));

    /// <summary>The page once <paramref name="item" /> has <paramref name="weight" />.</summary>
    public GoalView Weighed(GoalItem item, int weight) =>
        WithSubgoals(rows => rows.Select(row => row.Goal.Id == item.SubgoalId ? row.Weighed(weight) : row)).WithWork(rows => rows.Select(row => row.Item == item ? row.Weighed(weight) : row));

    /// <summary>The page once the value with <paramref name="valueId" /> is taken off.</summary>
    public GoalView WithoutValue(long valueId) => this with
    {
        Progress = Progress with { Values = Progress.Values.Where(value => value.Id != valueId).ToList(), EarlierValues = Progress.EarlierValues.Where(value => value.Id != valueId).ToList() },
    };

    private GoalView WithSubgoals(Func<IEnumerable<ConnectedGoalRow>, IEnumerable<ConnectedGoalRow>> change) => this with { Connections = Connections with { Subgoals = change(Connections.Subgoals).ToList() } };

    private GoalView WithWork(Func<IEnumerable<ConnectedWorkRow>, IEnumerable<ConnectedWorkRow>> change) => this with { Connections = Connections with { Work = change(Connections.Work).ToList() } };
}

/// <summary>What a goal's page reads beside the goal: what it is connected to, how far it is and its Status updates.</summary>
public readonly record struct GoalViewReadout(GoalConnections Connections, GoalProgress Progress, GoalStatusUpdateList Updates);
