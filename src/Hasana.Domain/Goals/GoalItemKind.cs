namespace Hasana.Domain.Goals;

/// <summary>What kind of item is connected to a goal.</summary>
public enum GoalItemKind
{
    /// <summary>Another goal, which sits under the goal as its sub-goal.</summary>
    Goal,

    Project,

    Portfolio,
}
