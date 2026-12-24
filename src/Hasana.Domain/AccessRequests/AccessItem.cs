namespace Hasana.Domain.AccessRequests;

/// <summary>A project, portfolio or goal an Access request asks to read.</summary>
public readonly record struct AccessItem(AccessItemKind Kind, long Id)
{
    /// <summary>The id of the project; null when the item is no project.</summary>
    public long? ProjectId => Kind == AccessItemKind.Project ? Id : null;

    /// <summary>The id of the portfolio; null when the item is no portfolio.</summary>
    public long? PortfolioId => Kind == AccessItemKind.Portfolio ? Id : null;

    /// <summary>The id of the goal; null when the item is no goal.</summary>
    public long? GoalId => Kind == AccessItemKind.Goal ? Id : null;

    /// <summary>The project with <paramref name="projectId" />.</summary>
    public static AccessItem OfProject(long projectId) => new(AccessItemKind.Project, projectId);

    /// <summary>The portfolio with <paramref name="portfolioId" />.</summary>
    public static AccessItem OfPortfolio(long portfolioId) => new(AccessItemKind.Portfolio, portfolioId);

    /// <summary>The goal with <paramref name="goalId" />.</summary>
    public static AccessItem OfGoal(long goalId) => new(AccessItemKind.Goal, goalId);

    /// <summary>The item <paramref name="reference" /> names.</summary>
    public static AccessItem Of(IAccessItemReference reference) => reference switch
    {
        { ProjectId: { } projectId } => OfProject(projectId),
        { PortfolioId: { } portfolioId } => OfPortfolio(portfolioId),
        _ => OfGoal(reference.GoalId!.Value),
    };
}
