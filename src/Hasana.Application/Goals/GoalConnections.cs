namespace Hasana.Application.Goals;

/// <summary>
///     What a goal is connected to, as far as the caller may read it: the goals under it and the projects and portfolios, both in the order they were connected, the goals it
///     sits under by name, and whether a goal under it, or a project or portfolio, is out of the caller's sight.
/// </summary>
public sealed record GoalConnections(IReadOnlyList<ConnectedGoalRow> Subgoals, IReadOnlyList<ConnectedWorkRow> Work, IReadOnlyList<GoalSummary> Parents, bool HasHiddenGoals, bool HasHiddenWork)
{
    /// <summary>Whether anything connected to the goal is out of the caller's sight.</summary>
    public bool HasHiddenItems => HasHiddenGoals || HasHiddenWork;
}
