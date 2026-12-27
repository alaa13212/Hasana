using Hasana.Domain.Goals;

namespace Hasana.Infrastructure.Goals;

/// <summary>Goals with everything their progress is worked out from, as read at one moment and whoever asks.</summary>
internal sealed class GoalTree(IReadOnlyList<GoalNode> goals, IReadOnlyList<GoalConnection> connections, IReadOnlyDictionary<long, ProjectMilestoneStanding> projects)
{
    private readonly Dictionary<long, GoalNode> _goals = goals.ToDictionary(goal => goal.Id);
    private readonly ILookup<long, GoalConnection> _connections = connections.ToLookup(connection => connection.GoalId);
    private readonly Dictionary<long, GoalStanding?> _standings = new();

    /// <summary>Whether the goal with <paramref name="goalId" /> was there when the tree was read.</summary>
    public bool Holds(long goalId) => _goals.ContainsKey(goalId);

    /// <summary>How far the goal with <paramref name="goalId" /> is: a closed one as it was when it closed; null for one without a measure, one nothing counts towards and one that is gone.</summary>
    public GoalStanding? StandingOf(long goalId)
    {
        Stack<long> waiting = new([goalId]);
        HashSet<long> opened = new();
        while (waiting.TryPeek(out long id))
        {
            if (!_standings.ContainsKey(id) && opened.Add(id))
            {
                foreach (long subgoalId in CountedSubgoalsOf(id))
                    waiting.Push(subgoalId);

                continue;
            }

            waiting.Pop();
            if (!_standings.ContainsKey(id))
                _standings[id] = WorkOut(id);
        }

        return _standings[goalId];
    }

    /// <summary>The number of the progress line of the goal with <paramref name="goalId" />; 0 for one that is gone.</summary>
    public int LineOf(long goalId) => _goals.TryGetValue(goalId, out GoalNode? goal) ? goal.Line : 0;

    /// <summary>What <paramref name="connection" /> gives to the goal it is of, which is one of the tree.</summary>
    public GoalContribution ContributionOf(GoalConnection connection)
    {
        if (connection.IsRelatedByWeight)
            return GoalContribution.None(GoalItemCounting.Related);

        GoalMeasure measure = _goals[connection.GoalId].Measure;
        if (connection.SubgoalId is not { } subgoalId)
            return GoalContribution.Of(measure, MilestonesOf(connection));

        if (!_goals.TryGetValue(subgoalId, out GoalNode? subgoal))
            return GoalContribution.None(GoalItemCounting.Related);

        return GoalContribution.Of(measure, new SubgoalStanding(subgoal.Measure, StandingOf(subgoalId)?.Current, subgoal.Result));
    }

    /// <summary>How the project of <paramref name="connection" /> stands on its Milestones; null for related work and anything but a Delivery project of a goal measured by them.</summary>
    public ProjectMilestoneStanding? MilestonesOf(GoalConnection connection) =>
        !connection.IsRelatedByWeight && _goals[connection.GoalId].Measure.Kind == GoalMeasureKind.Milestones && connection.ProjectId is { } projectId && projects.TryGetValue(projectId, out ProjectMilestoneStanding standing) ? standing : null;

    /// <summary>The ids of the goals the progress of the one with <paramref name="goalId" /> is worked out from.</summary>
    private IEnumerable<long> CountedSubgoalsOf(long goalId) =>
        _goals.TryGetValue(goalId, out GoalNode? goal) && goal.IsCountingSubgoals ? _connections[goalId].Select(connection => connection.SubgoalId).OfType<long>() : [];

    /// <summary>How far one goal is, once its sub-goals are worked out.</summary>
    private GoalStanding? WorkOut(long goalId)
    {
        if (!_goals.TryGetValue(goalId, out GoalNode? goal))
            return null;

        if (goal.IsClosed)
            return goal.ClosedAt;

        return goal.CurrentOf(_connections[goalId].Select(connection => (ContributionOf(connection), connection.Weight))) is { } current ? new GoalStanding(goal.Measure, current) : null;
    }
}
