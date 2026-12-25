namespace Hasana.Application.Goals;

/// <summary>Which items are offered to connect to a goal.</summary>
public enum GoalChoiceKind
{
    Goal,

    /// <summary>Every project, whatever its kind.</summary>
    Project,

    DeliveryProject,

    Backlog,

    Portfolio,
}
