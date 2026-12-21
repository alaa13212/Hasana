namespace Hasana.Domain.AccessRequests;

/// <summary>A project or portfolio an Access request asks to read.</summary>
public readonly record struct AccessItem(AccessItemKind Kind, long Id)
{
    /// <summary>The id of the project; null when the item is a portfolio.</summary>
    public long? ProjectId => Kind == AccessItemKind.Project ? Id : null;

    /// <summary>The id of the portfolio; null when the item is a project.</summary>
    public long? PortfolioId => Kind == AccessItemKind.Portfolio ? Id : null;

    /// <summary>The project with <paramref name="projectId" />.</summary>
    public static AccessItem OfProject(long projectId) => new(AccessItemKind.Project, projectId);

    /// <summary>The portfolio with <paramref name="portfolioId" />.</summary>
    public static AccessItem OfPortfolio(long portfolioId) => new(AccessItemKind.Portfolio, portfolioId);

    /// <summary>The project with <paramref name="projectId" /> when it is set, otherwise the portfolio with <paramref name="portfolioId" />.</summary>
    public static AccessItem Of(long? projectId, long? portfolioId) => projectId is { } id ? OfProject(id) : OfPortfolio(portfolioId!.Value);
}
