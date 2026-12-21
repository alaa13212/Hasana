namespace Hasana.Application.Portfolios;

/// <summary>What changing what a portfolio lists asks: the projects to add and those to remove.</summary>
public sealed class PortfolioItemsForm
{
    public long PortfolioId { get; set; }

    /// <summary>The ids of the projects to add, after those listed already.</summary>
    public IReadOnlyList<long> AddedProjectIds { get; set; } = [];

    /// <summary>The ids of the projects to remove.</summary>
    public IReadOnlyList<long> RemovedProjectIds { get; set; } = [];
}
