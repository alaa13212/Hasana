namespace Hasana.Domain.Goals;

/// <summary>A goal, project or portfolio that is connected to a goal or may be.</summary>
public readonly record struct GoalItem(GoalItemKind Kind, long Id)
{
    /// <summary>The id of the sub-goal; null when the item is no goal.</summary>
    public long? SubgoalId => IdAs(GoalItemKind.Goal);

    /// <summary>The id of the project; null when the item is no project.</summary>
    public long? ProjectId => IdAs(GoalItemKind.Project);

    /// <summary>The id of the portfolio; null when the item is no portfolio.</summary>
    public long? PortfolioId => IdAs(GoalItemKind.Portfolio);

    private long? IdAs(GoalItemKind kind) => Kind == kind ? Id : null;
}
